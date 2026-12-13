using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Queue;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

public class QueueExceptionTests : OfflineTest
{
    [Fact]
    public void QueueException_IsMessageException()
    {
        var ex = new QueueException("Failed", new InvalidOperationException("inner"));

        Assert.IsAssignableFrom<MessageException>(ex);
        Assert.Equal(QueueException.SendFailedCode, ex.ErrorCode);
        Assert.Contains("inner", ex.InnerException!.Message);
        Assert.IsNotType<InvalidOperationException>(ex.InnerException);
    }

    [Fact]
    public void QueueException_CustomCode_IsKept()
    {
        var ex = new QueueException("Failed", null!, "CUSTOM");

        Assert.Equal("CUSTOM", ex.Code);
    }
}
