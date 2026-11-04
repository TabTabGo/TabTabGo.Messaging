using Azure.Storage.Queues;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Queue.AzureStorage;
using Testcontainers.Azurite;

namespace TabTabGo.Messaging.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class AzureQueueAzuriteTests : IAsyncLifetime
{
    private AzuriteContainer? _azurite;

    public async Task InitializeAsync()
    {
        if (!DockerFactAttribute.IsDockerAvailable && !DockerFactAttribute.IsCi)
        {
            return;
        }

        // --skipApiVersionCheck: the SDK may use a newer Storage API version than this Azurite build lists.
        if (!DockerFactAttribute.IsDockerAvailable)
        {
            throw new InvalidOperationException("Docker is required in CI: the integration tier must not be skipped.");
        }

        _azurite = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite@sha256:0a47e12e3693483cef5c71f35468b91d751611f172d2f97414e9c69113b106d9") // 3.34.0
            .WithCommand("--skipApiVersionCheck")
            .Build();
        await _azurite.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_azurite != null)
        {
            await _azurite.DisposeAsync();
        }
    }

    private AzureStorageQueueManager Manager() => new(
        Options.Create(new AzureStorageConfiguration { ConnectionString = _azurite!.GetConnectionString() }),
        NullLogger<AzureStorageQueueManager>.Instance);

    private QueueClient Queue(string name) => new(_azurite!.GetConnectionString(), name);

    private static async Task<string> ReceiveSingle(QueueClient queue)
    {
        var received = await queue.ReceiveMessagesAsync(1);
        return Assert.Single(received.Value).MessageText;
    }

    [DockerFact]
    public async Task Azurite_AddToQueue_CreatesQueue()
    {
        await Manager().AddToQueue("hello", "created-by-manager");

        Assert.True((await Queue("created-by-manager").ExistsAsync()).Value);
    }

    [DockerFact]
    public async Task Azurite_AddToQueue_PayloadMatchesV6WireFormat()
    {
        // The 6.x wire format: JsonConvert.SerializeObject(message) with default settings, no Base64.
        var id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        await Manager().AddToQueue(id, "wire-guid");
        await Manager().AddToQueue(42, "wire-int");
        await Manager().AddToQueue(new Order { Id = 7, Name = "x", Tags = new[] { "a", "b" } }, "wire-poco");

        Assert.Equal("\"0f8fad5b-d9cb-469f-a165-70867728950e\"", await ReceiveSingle(Queue("wire-guid")));
        Assert.Equal("42", await ReceiveSingle(Queue("wire-int")));
        Assert.Equal("{\"Id\":7,\"Name\":\"x\",\"Tags\":[\"a\",\"b\"]}", await ReceiveSingle(Queue("wire-poco")));
    }

    private sealed class Order
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string[]? Tags { get; set; }
    }
}
