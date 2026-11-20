using System;
using TabTabGo.Messaging.Exceptions;

namespace TabTabGo.Messaging.Queue;

/// <summary>Raised when a message cannot be added to a queue.</summary>
public class QueueException : MessageException
{
    /// <summary>The default error code of a failed enqueue.</summary>
    public const string SendFailedCode = "MESSAGING_QUEUE_SEND_FAILED";

    /// <summary>Initialises a new instance.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="inner">The cause.</param>
    /// <param name="code">The error code; defaults to <see cref="SendFailedCode"/>.</param>
    public QueueException(string message, Exception? inner = null, string code = SendFailedCode)
        : base(message, inner, code)
    {
    }
}
