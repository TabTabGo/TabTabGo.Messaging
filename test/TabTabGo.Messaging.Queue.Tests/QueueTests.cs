using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Queue.Tests;

/// <summary>The queue port and <see cref="QueueException"/>.</summary>
public class QueueTests : OfflineTest
{
    private sealed class RecordingQueue : QueueManager
    {
        public List<(object? Message, string Queue)> Added { get; } = new();

        public override Task AddToQueue<T>(T message, string queueName, CancellationToken cancellationToken = default)
        {
            Added.Add((message, queueName));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void QueueException_IsAMessageExceptionAndAnApiException()
    {
        var ex = new QueueException("Failed", new InvalidOperationException("inner for alice@example.test"));

        Assert.IsAssignableFrom<MessageException>(ex);
        Assert.IsAssignableFrom<TabTabGo.Core.Exceptions.ApiException>(ex);
        Assert.Equal(QueueException.SendFailedCode, ex.Code);
        Assert.Equal(502, (int)ex.HttpStatusCode);
        Assert.DoesNotContain("alice", ex.ToString());
        Assert.IsNotType<InvalidOperationException>(ex.InnerException);
    }

    [Fact]
    public void QueueException_CustomCode_IsKept() => Assert.Equal("CUSTOM", new QueueException("Failed", null, "CUSTOM").Code);

    [Fact]
    public void QueueException_DefaultsToTheDocumentedCode() => Assert.Equal("MESSAGING_QUEUE_SEND_FAILED", QueueException.SendFailedCode);

    [Fact]
    public async Task QueueManager_IsAnIQueueManager_AndHandsTheMessageToTheImplementation()
    {
        var queue = new RecordingQueue();
        IQueueManager port = queue;

        await port.AddToQueue("payload", "orders");

        Assert.Equal(("payload", "orders"), Assert.Single(queue.Added));
    }
}
