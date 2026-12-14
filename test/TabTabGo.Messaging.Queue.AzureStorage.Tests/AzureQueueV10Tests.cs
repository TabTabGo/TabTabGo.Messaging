using Azure;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Queue;
using TabTabGo.Messaging.Queue.AzureStorage;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Queue.AzureStorage.Tests;

/// <summary>Azure queue manager v10 (MSG-66..68): cached client, queue created once, no payload in logs, failures throw.</summary>
public class AzureQueueV10Tests : OfflineTest
{
    private sealed class Rig
    {
        public Mock<QueueServiceClient> Service { get; } = new();
        public Mock<QueueClient> Queue { get; } = new();
        public List<string> Sent { get; } = new();
        public int Created;

        public Rig()
        {
            Service.Setup(s => s.GetQueueClient(It.IsAny<string>())).Returns(Queue.Object);
            Queue.Setup(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()))
                .Callback(() => Interlocked.Increment(ref Created))
                .ReturnsAsync(Mock.Of<Response>());
            Queue.Setup(q => q.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<string, CancellationToken>((text, _) =>
                {
                    lock (Sent)
                    {
                        Sent.Add(text);
                    }
                })
                .ReturnsAsync(Response.FromValue(QueuesModelFactory.SendReceipt("message-id-1", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "r", DateTimeOffset.UtcNow), Mock.Of<Response>()));
        }

        public AzureStorageQueueManager Manager(CapturingLogger<AzureStorageQueueManager>? log = null) =>
            new(Service.Object, log ?? new CapturingLogger<AzureStorageQueueManager>());
    }

    [Fact]
    public async Task AddToQueue_CreatesQueueOnce_AndNeverCallsExists()
    {
        var rig = new Rig();
        var manager = rig.Manager();

        for (var i = 0; i < 3; i++) await manager.AddToQueue(i, "orders");

        Assert.Equal(1, rig.Created);
        rig.Service.Verify(s => s.GetQueueClient("orders"), Times.Once);
        rig.Queue.Verify(q => q.Exists(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(new[] { "0", "1", "2" }, rig.Sent);
    }

    [Fact]
    public async Task AddToQueue_ConcurrentFirstSends_CreateOnce()
    {
        var rig = new Rig();
        var manager = rig.Manager();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => manager.AddToQueue(i, "orders")));

        Assert.Equal(1, rig.Created);
        Assert.Equal(20, rig.Sent.Count);
    }

    [Fact]
    public async Task AddToQueue_TwoQueues_TwoClients()
    {
        var rig = new Rig();
        var manager = rig.Manager();

        await manager.AddToQueue(1, "a");
        await manager.AddToQueue(1, "b");

        rig.Service.Verify(s => s.GetQueueClient("a"), Times.Once);
        rig.Service.Verify(s => s.GetQueueClient("b"), Times.Once);
        Assert.Equal(2, rig.Created);
    }

    [Fact]
    public async Task AddToQueue_SendFails_Throws_NotSilentlyDropped()
    {
        var rig = new Rig();
        rig.Queue.Setup(q => q.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new RequestFailedException("down"));

        var ex = await Assert.ThrowsAsync<QueueException>(() => rig.Manager().AddToQueue(1, "orders"));

        Assert.Equal("MESSAGING_QUEUE_SEND_FAILED", ex.Code);
        Assert.Equal(502, (int)ex.HttpStatusCode);
    }

    [Fact]
    public async Task AddToQueue_CreateFailsOnce_RetriesTheCreateOnTheNextCall()
    {
        var rig = new Rig();
        var calls = 0;
        rig.Queue.Setup(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .Returns(() => ++calls == 1 ? throw new RequestFailedException("transient") : Task.FromResult(Mock.Of<Response>()));
        var manager = rig.Manager();

        await Assert.ThrowsAsync<QueueException>(() => manager.AddToQueue(1, "orders"));
        await manager.AddToQueue(2, "orders");

        Assert.Equal(2, calls);
        Assert.Equal("2", Assert.Single(rig.Sent));
    }

    [Fact]
    public async Task AddToQueue_LogHasNoPayload()
    {
        var rig = new Rig();
        var log = new CapturingLogger<AzureStorageQueueManager>();

        await rig.Manager(log).AddToQueue(new { Email = "alice@example.test", Token = "tok-482913" }, "orders");

        Assert.NotEmpty(log.Entries);
        Assert.DoesNotContain("alice", log.Text);
        Assert.DoesNotContain("482913", log.Text);
        Assert.Contains("orders", log.Text);
    }

    [Fact]
    public async Task AddToQueue_Failure_LogHasNoPayload()
    {
        var rig = new Rig();
        rig.Queue.Setup(q => q.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new RequestFailedException("alice@example.test 482913"));
        var log = new CapturingLogger<AzureStorageQueueManager>();

        await Assert.ThrowsAsync<QueueException>(() => rig.Manager(log).AddToQueue(new { Email = "alice@example.test" }, "orders"));

        Assert.DoesNotContain("alice", log.Text);
        Assert.DoesNotContain("482913", log.Text);
    }

    [Fact]
    public async Task AddToQueue_PayloadsMatchTheV6WireFormat()
    {
        var rig = new Rig();
        var manager = rig.Manager();
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");

        await manager.AddToQueue(7, "q");
        await manager.AddToQueue(id, "q");
        await manager.AddToQueue(new { Id = 1, Name = "x" }, "q");

        Assert.Equal(new[] { "7", "\"11111111-2222-3333-4444-555555555555\"", "{\"Id\":1,\"Name\":\"x\"}" }, rig.Sent);
    }

    [Fact]
    public async Task AddToQueue_PassesTheCancellationTokenToTheSend_AndNotToTheSharedCreate()
    {
        var rig = new Rig();
        using var cts = new CancellationTokenSource();

        await rig.Manager().AddToQueue(1, "q", cts.Token);

        // The create is shared by every caller of the queue, so it is not tied to the first caller's token.
        rig.Queue.Verify(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), CancellationToken.None), Times.Once);
        rig.Queue.Verify(q => q.SendMessageAsync(It.IsAny<string>(), cts.Token), Times.Once);
    }

    [Fact]
    public void Constructors_RejectNull()
    {
        Assert.Throws<ArgumentNullException>(() => new AzureStorageQueueManager((QueueServiceClient)null!, new CapturingLogger<AzureStorageQueueManager>()));
        Assert.Throws<ArgumentNullException>(() => new AzureStorageQueueManager(new Mock<QueueServiceClient>().Object, null!));
        Assert.Throws<ArgumentNullException>(() => new AzureStorageQueueManager((IOptions<AzureStorageConfiguration>)null!, new CapturingLogger<AzureStorageQueueManager>()));
    }

    [Fact]
    public async Task AddToQueue_NullQueueName_ArgumentException()
    {
        var manager = new Rig().Manager();

        await Assert.ThrowsAnyAsync<ArgumentException>(() => manager.AddToQueue(1, " "));
    }

    [Fact]
    public async Task AddToQueue_MissingConnectionString_ThrowsQueueException()
    {
        var manager = new AzureStorageQueueManager(Options.Create(new AzureStorageConfiguration()), new CapturingLogger<AzureStorageQueueManager>());

        var ex = await Assert.ThrowsAsync<QueueException>(() => manager.AddToQueue(1, "orders"));

        Assert.Equal("MESSAGING_QUEUE_SEND_FAILED", ex.Code);
    }
}
