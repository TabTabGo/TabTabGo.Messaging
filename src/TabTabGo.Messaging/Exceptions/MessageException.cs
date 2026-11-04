using System;
using System.Net;
using Microsoft.Extensions.Logging;
using TabTabGo.Core.Exceptions;

namespace TabTabGo.Messaging.Exceptions;

/// <summary>
/// Error raised by a messaging client. It is a Core <see cref="ApiException"/>, so hosts that use Core's error
/// middleware render it with its <see cref="ApiException.ErrorCode"/>. On the v8 line the HTTP status stays at
/// Core's default (500), which keeps the 6.x behaviour for hosts.
/// </summary>
public class MessageException : ApiException
{
    /// <summary>Initialises a new instance with a message and an optional error code.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="code">The error code, stored in <see cref="ApiException.ErrorCode"/>.</param>
    public MessageException(string message, string code = null)
        : base(message, null, LogLevel.Error, null, HttpStatusCode.InternalServerError, code)
    {
    }

    /// <summary>Initialises a new instance that wraps the exception that caused it.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="inner">The cause.</param>
    /// <param name="code">The error code, stored in <see cref="ApiException.ErrorCode"/>.</param>
    public MessageException(string message, Exception inner, string code = null)
        : base(message, inner, LogLevel.Error, null, HttpStatusCode.InternalServerError, code)
    {
    }

    /// <summary>The error code. An alias of <see cref="ApiException.ErrorCode"/> kept for 6.x callers.</summary>
    public string Code
    {
        get => ErrorCode;
        set => ErrorCode = value;
    }
}
