using DotNet.Testcontainers.Containers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Azure.Core;
using Azure.Storage.Queues;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Queue.AzureStorage;
using Testcontainers.Azurite;
using Xunit.Abstractions;

namespace TabTabGo.Messaging.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class AzureQueueAzuriteTests : IAsyncLifetime
{
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan StepLimit = TimeSpan.FromSeconds(30);

    private readonly ITestOutputHelper _output;
    private AzuriteContainer? _azurite;

    public AzureQueueAzuriteTests(ITestOutputHelper output) => _output = output;

    public async Task InitializeAsync()
    {
        if (!DockerFactAttribute.IsDockerAvailable && !DockerFactAttribute.IsCi)
        {
            return;
        }

        if (!DockerFactAttribute.IsDockerAvailable)
        {
            throw new InvalidOperationException("Docker is required in CI: the integration tier must not be skipped.");
        }

        // The container start is retried ONCE, and only for a cancellation, a Docker API timeout or a ResourceReaper failure inside StartAsync (the Docker daemon or the
        // reaper container being slow): the half-started container is disposed first and the first failure goes to the test output. Anything else (a pull or
        // authentication error, a probe timeout, an assertion) is never retried.
        for (var attempt = 1; ; attempt++)
        {
            // --skipApiVersionCheck: the SDK may use a newer Storage API version than this Azurite build lists.
            _azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite@sha256:0a47e12e3693483cef5c71f35468b91d751611f172d2f97414e9c69113b106d9") // 3.34.0
                .WithCommand("--skipApiVersionCheck")
                .Build();
            try
            {
                await new Diag(_output, "Azurite container").RunAsync("start the Azurite container", StartLimit, _ => _azurite!.StartAsync());
                break;
            }
            catch (Exception ex) when (attempt == 1 && IsTransientStartFailure(ex))
            {
                _output.WriteLine($"[{nameof(AzureQueueAzuriteTests)}] the first start failed ({ex.GetType().Name}: {ex.Message}); disposing the half-started container and retrying once");
                await DisposeQuietly();
            }
            catch (Exception ex)
            {
                var tail = await LogTailAsync();
                await DisposeQuietly(); // a half-started container must not outlive a failed start
                if (ex is TimeoutException)
                {
                    throw new TimeoutException($"Azurite did not start within {StartLimit.TotalSeconds:F0}s ({ex.Message}). Container log tail: {tail}", ex);
                }

                throw new InvalidOperationException($"{nameof(AzureQueueAzuriteTests)}: the Azurite container could not be started ({ex.GetType().Name}: {ex.Message}). " +
                                                    $"If Docker Desktop is paused, unpause it. Container log tail: {tail}", ex);
            }
        }

        // "Started, port mapped" is not "the queue service answers": wait until a real queue request (create and delete a probe queue) succeeds.
        try
        {
            await WaitForQueueServiceAsync();
        }
        catch (Exception)
        {
            await DisposeQuietly();
            throw;
        }
    }

    private static bool IsTransientStartFailure(Exception ex)
    {
        for (var inner = ex; inner != null; inner = inner.InnerException)
        {
            if (inner is OperationCanceledException || inner is TimeoutException || inner is ResourceReaperException)
            {
                return true;
            }
        }

        return false;
    }

    // The last lines of the container log; a failing log read must never hide the start failure it is meant to explain.
    private async Task<string> LogTailAsync()
    {
        try
        {
            var (_, logs) = await _azurite!.GetLogsAsync();
            return logs[^Math.Min(logs.Length, 600)..];
        }
        catch (Exception ex)
        {
            return $"(the container log could not be read: {ex.GetType().Name}: {ex.Message})";
        }
    }

    // The container reports started before the emulator's queue endpoint answers a PUT (the failure was a 404 "Cannot PUT /devstoreaccount1/..."). Poll a real
    // request with a short backoff until it works, at most one minute; the timeout names the last error.
    private async Task WaitForQueueServiceAsync()
    {
        var watch = Stopwatch.StartNew();
        Exception? last = null;
        while (watch.Elapsed < TimeSpan.FromSeconds(60))
        {
            try
            {
                var probe = new QueueClient(_azurite!.GetConnectionString(), "readiness-probe", new QueueClientOptions
                {
                    Retry = { MaxRetries = 0, NetworkTimeout = TimeSpan.FromSeconds(5) },
                });
                await probe.CreateIfNotExistsAsync();
                await probe.DeleteIfExistsAsync();
                return;
            }
            catch (Exception ex)
            {
                last = ex;
                await Task.Delay(250);
            }
        }

        throw new TimeoutException($"The Azurite queue service did not answer a request within 60s (last error: {last?.GetType().Name}: {last?.Message}).", last);
    }

    private async Task DisposeQuietly()
    {
        try
        {
            if (_azurite != null)
            {
                await _azurite.DisposeAsync();
            }
        }
        catch (Exception)
        {
            // the original start failure is the useful error
        }
        finally
        {
            _azurite = null;
        }
    }

    public async Task DisposeAsync()
    {
        if (_azurite != null)
        {
            await _azurite.DisposeAsync();
        }
    }

    // One retry and a 10 s network timeout, so a broken connection fails within ~20 s with the Azure SDK's own error
    // instead of waiting through the default exponential retries.
    private QueueClient FastClient(string queueName) => new(_azurite!.GetConnectionString(), queueName, new QueueClientOptions
    {
        Retry = { MaxRetries = 1, NetworkTimeout = TimeSpan.FromSeconds(10), Mode = RetryMode.Fixed, Delay = TimeSpan.FromSeconds(1) },
    });

    private AzureStorageQueueManager Manager() => new(
        Options.Create(new AzureStorageConfiguration { ConnectionString = _azurite!.GetConnectionString() }),
        NullLogger<AzureStorageQueueManager>.Instance,
        (_, queueName) => FastClient(queueName));

    private QueueClient Queue(string name) => FastClient(name);

    private async Task AddAsync<T>(T message, string queue, [CallerMemberName] string test = "") =>
        await new Diag(_output, test).RunAsync($"AddToQueue({queue})", StepLimit, token => Manager().AddToQueue(message, queue, token));

    private async Task<string> ReceiveSingle(string queue, [CallerMemberName] string test = "")
    {
        var received = await new Diag(_output, test).RunAsync($"receive from {queue}", StepLimit, token => Queue(queue).ReceiveMessagesAsync(1, cancellationToken: token));
        return Assert.Single(received.Value).MessageText;
    }

    [DockerFact]
    public async Task Azurite_AddToQueue_CreatesQueue()
    {
        await AddAsync("hello", "created-by-manager");

        Assert.True((await new Diag(_output).RunAsync("queue exists", StepLimit, token => Queue("created-by-manager").ExistsAsync(token))).Value);
    }

    [DockerFact]
    public async Task Azurite_AddToQueue_PayloadMatchesV6WireFormat()
    {
        // The 6.x wire format: JsonConvert.SerializeObject(message) with default settings, no Base64.
        var id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        await AddAsync(id, "wire-guid");
        await AddAsync(42, "wire-int");
        await AddAsync(new Order { Id = 7, Name = "x", Tags = new[] { "a", "b" } }, "wire-poco");

        Assert.Equal("\"0f8fad5b-d9cb-469f-a165-70867728950e\"", await ReceiveSingle("wire-guid"));
        Assert.Equal("42", await ReceiveSingle("wire-int"));
        Assert.Equal("{\"Id\":7,\"Name\":\"x\",\"Tags\":[\"a\",\"b\"]}", await ReceiveSingle("wire-poco"));
    }

    private sealed class Order
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string[]? Tags { get; set; }
    }
}
