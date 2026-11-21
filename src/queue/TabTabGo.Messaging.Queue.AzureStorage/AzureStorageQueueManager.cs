using System.Collections.Concurrent;
using Azure.Storage.Queues;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;

namespace TabTabGo.Messaging.Queue.AzureStorage;

/// <summary>
/// Adds messages to Azure Storage queues. The payload is <c>JsonConvert.SerializeObject(message)</c> with default settings and
/// no Base64 (the 6.x wire format). One <see cref="QueueClient"/> is kept per queue name and the queue is created once; any failure
/// is a <see cref="QueueException"/>; the log carries the queue name and sizes, never the payload.
/// </summary>
public class AzureStorageQueueManager : QueueManager
{
    private readonly ILogger<AzureStorageQueueManager> _logger;
    private readonly Func<string, QueueClient> _queueClientFactory;
    private readonly ConcurrentDictionary<string, Lazy<Task<QueueClient>>> _queues = new(StringComparer.Ordinal);

    /// <summary>Creates the manager from a connection string in the options.</summary>
    public AzureStorageQueueManager(IOptions<AzureStorageConfiguration> configuration, ILogger<AzureStorageQueueManager> logger)
        : this(configuration, logger, (connectionString, queueName) => new QueueClient(connectionString, queueName))
    {
    }

    /// <summary>
    /// Creates the manager over a host-built <see cref="QueueServiceClient"/> (managed identity, custom pipeline) outside dependency
    /// injection; with injection use <c>AddTabTabGoAzureStorageQueue(services, client)</c>. The type has exactly one public
    /// constructor (the options one of 8.x), so registration by type always resolves it, with or without a client registered.
    /// </summary>
    /// <param name="serviceClient">The service client; it is used for every queue.</param>
    /// <param name="logger">The logger.</param>
    public static AzureStorageQueueManager Create(QueueServiceClient serviceClient, ILogger<AzureStorageQueueManager> logger) =>
        new(serviceClient, logger);

    internal AzureStorageQueueManager(QueueServiceClient serviceClient, ILogger<AzureStorageQueueManager> logger)
    {
        ArgumentNullException.ThrowIfNull(serviceClient);
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _queueClientFactory = serviceClient.GetQueueClient;
    }

    /// <summary>Test seam: lets unit tests supply a fake <see cref="QueueClient"/> (InternalsVisibleTo).</summary>
    internal AzureStorageQueueManager(IOptions<AzureStorageConfiguration> configuration, ILogger<AzureStorageQueueManager> logger,
        Func<string, string, QueueClient> queueClientFactory)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _queueClientFactory = queueName =>
        {
            var connectionString = configuration.Value?.ConnectionString;
            if (string.IsNullOrEmpty(connectionString))
            {
                throw new InvalidOperationException("The Azure Storage queue connection string is not configured");
            }

            return queueClientFactory(connectionString, queueName);
        };
    }

    /// <inheritdoc />
    public override async Task AddToQueue<T>(T message, string queueName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queueName);
        try
        {
            var queue = await GetQueue(queueName, cancellationToken).ConfigureAwait(false);
            var response = await queue.SendMessageAsync(JsonConvert.SerializeObject(message), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Message added to queue {QueueName} (message id length {IdLength})", queueName, response.Value.MessageId?.Length ?? 0);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Type name only: the text of a storage exception can carry the payload or the account.
            _logger.LogError("Failed to add a message to queue {QueueName}: {ExceptionType}", queueName, ex.GetType().Name);
            throw new QueueException("Failed to add message to " + queueName + " queue", ex);
        }
    }

    // One client per queue name; the queue is created once. The shared create task is built with CancellationToken.None: it must not
    // be cancelled by whichever caller happened to come first, so each caller waits for it with its own token. A create that failed
    // (or was cancelled) is not cached, so the next call retries it; a caller that merely stopped waiting leaves it in place.
    private async Task<QueueClient> GetQueue(string queueName, CancellationToken cancellationToken)
    {
        var entry = _queues.GetOrAdd(queueName, name => new Lazy<Task<QueueClient>>(() => CreateQueue(name)));
        try
        {
            return await entry.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            if (entry.Value.IsFaulted || entry.Value.IsCanceled)
            {
                _queues.TryRemove(new KeyValuePair<string, Lazy<Task<QueueClient>>>(queueName, entry));
            }

            throw;
        }
    }

    private async Task<QueueClient> CreateQueue(string queueName)
    {
        var client = _queueClientFactory(queueName);
        await client.CreateIfNotExistsAsync(new Dictionary<string, string>(), CancellationToken.None).ConfigureAwait(false);
        return client;
    }
}
