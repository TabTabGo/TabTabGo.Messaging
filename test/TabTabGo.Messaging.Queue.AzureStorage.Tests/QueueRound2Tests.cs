using Azure;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Moq;
using TabTabGo.Messaging.Queue;
using TabTabGo.Messaging.Queue.AzureStorage;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Queue.AzureStorage.Tests;

/// <summary>Round-2 fix: the cached queue-create task belongs to no single caller.</summary>
public class QueueRound2Tests : OfflineTest
{
    private static (AzureStorageQueueManager Manager, Mock<QueueClient> Queue, TaskCompletionSource<Response> Create) Rig()
    {
        var create = new TaskCompletionSource<Response>();
        var service = new Mock<QueueServiceClient>();
        var queue = new Mock<QueueClient>();
        service.Setup(s => s.GetQueueClient(It.IsAny<string>())).Returns(queue.Object);
        queue.Setup(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>())).Returns(create.Task);
        queue.Setup(q => q.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Response.FromValue(QueuesModelFactory.SendReceipt("id", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "r", DateTimeOffset.UtcNow), Mock.Of<Response>()));
        return (new AzureStorageQueueManager(service.Object, new CapturingLogger<AzureStorageQueueManager>()), queue, create);
    }

    [Fact]
    public async Task AddToQueue_FirstCallerCancels_OtherCallersAreNotPoisoned()
    {
        var (manager, queue, create) = Rig();
        using var first = new CancellationTokenSource();
        var cancelled = manager.AddToQueue(1, "q", first.Token);
        var other = manager.AddToQueue(2, "q");

        first.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        create.SetResult(Mock.Of<Response>());
        await other.WaitAsync(TimeSpan.FromSeconds(10));

        queue.Verify(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), CancellationToken.None), Times.Once);
        queue.Verify(q => q.SendMessageAsync("2", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddToQueue_FailedCreate_IsNotCached()
    {
        var (manager, queue, create) = Rig();
        create.SetException(new RequestFailedException("boom"));
        await Assert.ThrowsAsync<QueueException>(() => manager.AddToQueue(1, "q"));

        var retry = new TaskCompletionSource<Response>();
        queue.Setup(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>())).Returns(retry.Task);
        retry.SetResult(Mock.Of<Response>());
        await manager.AddToQueue(2, "q");

        queue.Verify(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), CancellationToken.None), Times.Exactly(2));
    }
}
