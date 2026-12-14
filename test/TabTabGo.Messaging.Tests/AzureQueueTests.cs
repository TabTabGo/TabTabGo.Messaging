using Azure;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Queue;
using TabTabGo.Messaging.Queue.AzureStorage;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

public class AzureQueueTests : OfflineTest
{
    private static AzureStorageQueueManager Create(Mock<QueueClient>? client, string? connectionString = "UseDevelopmentStorage=true")
    {
        var options = Options.Create(new AzureStorageConfiguration { ConnectionString = connectionString });
        return new AzureStorageQueueManager(options, NullLogger<AzureStorageQueueManager>.Instance,
            (_, _) => client!.Object);
    }

    private static Mock<QueueClient> HappyClient(List<string> sent)
    {
        var client = new Mock<QueueClient>();
        client.Setup(c => c.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Mock.Of<Response>());
        client.Setup(c => c.Exists(It.IsAny<CancellationToken>()))
            .Returns(Response.FromValue(true, Mock.Of<Response>()));
        client.Setup(c => c.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, CancellationToken>((text, _) => sent.Add(text))
            .ReturnsAsync(Response.FromValue(QueuesModelFactory.SendReceipt("id", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "r", DateTimeOffset.UtcNow), Mock.Of<Response>()));
        return client;
    }

    [Fact]
    public async Task AddToQueue_Succeeds_SendsJsonPayload()
    {
        var sent = new List<string>();
        var manager = Create(HappyClient(sent));

        await manager.AddToQueue(new { Id = 7, Name = "x" }, "orders");

        Assert.Equal("{\"Id\":7,\"Name\":\"x\"}", Assert.Single(sent));
    }

    [Fact]
    public async Task AddToQueue_ServiceFails_ThrowsQueueException()
    {
        var client = new Mock<QueueClient>();
        var boom = new RequestFailedException("service down for alice@example.com 482913");
        client.Setup(c => c.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(boom);
        var manager = Create(client);

        var ex = await Assert.ThrowsAsync<QueueException>(() => manager.AddToQueue(1, "orders"));

        Assert.NotSame(boom, ex.InnerException);
        Assert.Contains("service down", ex.InnerException!.Message);
        Assert.DoesNotContain("alice", ex.ToString());
        Assert.DoesNotContain("482913", Newtonsoft.Json.JsonConvert.SerializeObject(ex));
        Assert.Equal("Failed to add message to orders queue", ex.Detail);
        Assert.DoesNotContain("orders", ex.Message);
    }

    [Fact]
    public async Task AddToQueue_MissingConnectionString_ThrowsQueueException()
    {
        var manager = Create(new Mock<QueueClient>(), connectionString: null);

        var ex = await Assert.ThrowsAsync<QueueException>(() => manager.AddToQueue(1, "orders"));

        Assert.Contains("connection string is not configured", ex.InnerException!.Message);
    }

    [Fact]
    public async Task AddToQueue_PassesCancellationToken()
    {
        var sent = new List<string>();
        var client = HappyClient(sent);
        using var cts = new CancellationTokenSource();

        await Create(client).AddToQueue(1, "orders", cts.Token);

        client.Verify(c => c.SendMessageAsync(It.IsAny<string>(), cts.Token), Times.Once);
    }
}
