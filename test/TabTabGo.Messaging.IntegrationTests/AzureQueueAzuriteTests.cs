using System.Text.RegularExpressions;
using Docker.DotNet.Models;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Azure.Core;
using Azure.Storage.Queues;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Queue.AzureStorage;
using Testcontainers.Azurite;

namespace TabTabGo.Messaging.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class AzureQueueAzuriteTests : IAsyncLifetime
{
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan StepLimit = TimeSpan.FromSeconds(30);

    private readonly ITestOutputHelper _output;
    private AzuriteContainer? _azurite;

    public AzureQueueAzuriteTests(ITestOutputHelper output) => _output = output;

    private static readonly TimeSpan ProbeLimit = TimeSpan.FromSeconds(60);
    // No HttpClient timeout: the probe's own 5-second token is the one clear source of a timeout (a hung listener is "not answering", see AzuriteReadiness).
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public async ValueTask InitializeAsync()
    {
        if (!DockerFactAttribute.IsDockerAvailable && !DockerFactAttribute.IsCi)
        {
            return;
        }

        if (!DockerFactAttribute.IsDockerAvailable)
        {
            throw new InvalidOperationException("Docker is required in CI: the integration tier must not be skipped.");
        }

        // One retry only, for a failure a second container can cure (see AzuriteReadiness.IsRetryable): a cancellation, a Docker timeout, a ResourceReaper failure, a
        // port that is already allocated, or a FOREIGN listener answering on the port. The first failure goes to the test output and the half-started container is
        // always disposed; a probe timeout, an assertion and a pull or authentication error are never retried.
        await AzuriteReadiness.RunWithRetryAsync(
            StartAndProbeAsync,
            DisposeQuietly,
            message => _output.WriteLine($"[{nameof(AzureQueueAzuriteTests)}] {message}"),
            TestContext.Current.CancellationToken);
    }

    private async Task StartAndProbeAsync(int attempt)
    {
        // --skipApiVersionCheck: the SDK may use a newer Storage API version than this Azurite build lists.
        // The ports are bound to 127.0.0.1 only: Docker then allocates free LOOPBACK ports, and an unrelated process that listens on the same port number on
        // loopback (it can shadow a 0.0.0.0 binding) cannot be picked.
        _azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite@sha256:0a47e12e3693483cef5c71f35468b91d751611f172d2f97414e9c69113b106d9") // 3.34.0
            .WithCommand("--skipApiVersionCheck")
            .WithCreateParameterModifier(parameters => BindToLoopback(parameters, _azurite!.Hostname))
            .Build();
        try
        {
            await new Diag(_output, "Azurite container").RunAsync("start the Azurite container", StartLimit, token => _azurite!.StartAsync(token));
        }
        catch (Exception ex)
        {
            var tail = await LogTailAsync();
            if (ex is TimeoutException)
            {
                throw new TimeoutException($"Azurite did not start within {StartLimit.TotalSeconds:F0}s ({ex.Message}). Container log tail: {tail}", ex);
            }

            throw new InvalidOperationException($"{nameof(AzureQueueAzuriteTests)}: the Azurite container could not be started ({ex.GetType().Name}: {ex.Message}). " +
                                                $"If Docker Desktop is paused, unpause it. Container log tail: {tail}", ex);
        }

        // "Started, port mapped" is not "the queue service answers": check that AZURITE answers, then do a real queue round trip.
        await AzuriteReadiness.WaitForAzuriteAsync(Http, QueueEndpoint(), QueueRoundTripAsync, DescribeAsync, ProbeLimit, TimeSpan.FromMilliseconds(250), cancellationToken: TestContext.Current.CancellationToken);
    }

    // Loopback only when the Docker host Testcontainers addresses (the container's Hostname: the TESTCONTAINERS_HOST_OVERRIDE, DOCKER_HOST or local socket value) is the local
    // machine. For a remote or non-loopback host (docker-in-docker, a gateway IP, host.docker.internal) the default binding stays and the readiness probe's wrong-listener
    // check is the protection.
    private void BindToLoopback(CreateContainerParameters parameters, string host)
    {
        var loopback = AzuriteReadiness.IsLoopbackDockerHost(host);
        _output.WriteLine($"[{nameof(AzureQueueAzuriteTests)}] Docker host '{host}': ports bound to {(loopback ? "127.0.0.1" : "the default interfaces")}");
        if (!loopback || parameters.HostConfig?.PortBindings is null)
        {
            return;
        }

        foreach (var bindings in parameters.HostConfig.PortBindings.Values)
        {
            foreach (var binding in bindings)
            {
                binding.HostIP = "127.0.0.1";
            }
        }
    }

    // The queue endpoint exactly as the SDK will use it (host and mapped port come from the connection string).
    private Uri QueueEndpoint()
    {
        var match = Regex.Match(_azurite!.GetConnectionString(), "QueueEndpoint=([^;]+)");
        return match.Success ? new Uri(match.Groups[1].Value) : throw new InvalidOperationException("The Azurite connection string has no QueueEndpoint.");
    }

    private async Task QueueRoundTripAsync()
    {
        var probe = new QueueClient(_azurite!.GetConnectionString(), "readiness-probe", new QueueClientOptions
        {
            Retry = { MaxRetries = 0, NetworkTimeout = TimeSpan.FromSeconds(5) },
        });
        await probe.CreateIfNotExistsAsync();
        await probe.DeleteIfExistsAsync();
    }

    private async Task<string> DescribeAsync() =>
        $"Mapped queue port: {_azurite!.GetMappedPublicPort(AzuriteBuilder.QueuePort)}. Container log tail (stdout): {await LogTailAsync()}";

    // The last lines of the container's STDOUT (the first slot of the (Stdout, Stderr) tuple); a failing log read must never hide the failure it is meant to explain.
    private async Task<string> LogTailAsync()
    {
        try
        {
            var (stdout, _) = await _azurite!.GetLogsAsync();
            return stdout[^Math.Min(stdout.Length, 600)..];
        }
        catch (Exception ex)
        {
            return $"(the container log could not be read: {ex.GetType().Name}: {ex.Message})";
        }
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
            // the original failure is the useful error
        }
        finally
        {
            _azurite = null;
        }
    }

    public async ValueTask DisposeAsync()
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
