using System;
using System.Net;
using Microsoft.Extensions.Logging;
using TabTabGo.Core.Exceptions;

namespace TabTabGo.Messaging.Exceptions;

/// <summary>
/// Error raised by a messaging client. It is a Core <see cref="ApiException"/>, so hosts that use Core's error
/// handling render it with its <see cref="ApiException.ErrorCode"/>. Core renders <c>Message</c> to API clients
/// whatever the status, so <see cref="Exception.Message"/> is always a generic, client-safe text chosen from the
/// error code. The caller's text (provider error text, status lines) is kept redacted in <see cref="Detail"/> and in
/// <see cref="ToString"/> for server-side logs, and is never rendered. The HTTP status follows the error code (400, 404, 502, 503; 500 otherwise).
/// </summary>
public class MessageException : ApiException
{
    private const string GenericText = "The messaging operation failed.";

    /// <summary>Initialises a new instance with detail text and an optional error code.</summary>
    /// <param name="message">Detail for server-side logs. It is redacted and not exposed as <c>Message</c>.</param>
    /// <param name="code">The error code, stored in <see cref="ApiException.ErrorCode"/>.</param>
    public MessageException(string message, string? code = null)
        : base(SafeText(code), null, LogLevel.Error, null, StatusFor(code), code)
    {
        Detail = MessageRedaction.Redact(message);
    }

    /// <summary>Initialises a new instance that wraps the exception that caused it.</summary>
    /// <param name="message">Detail for server-side logs. It is redacted and not exposed as <c>Message</c>.</param>
    /// <param name="inner">The cause.</param>
    /// <param name="code">The error code, stored in <see cref="ApiException.ErrorCode"/>.</param>
    public MessageException(string message, Exception? inner, string? code = null)
        : base(SafeText(code), Sanitize(inner), LogLevel.Error, null, StatusFor(code), code)
    {
        Detail = MessageRedaction.Redact(message);
    }

    /// <summary>The error code. An alias of <see cref="ApiException.ErrorCode"/> kept for 6.x callers.</summary>
    public string? Code
    {
        get => ErrorCode;
        set => ErrorCode = value;
    }

    /// <summary>Redacted detail for server-side use. Never serialised.</summary>
    [Newtonsoft.Json.JsonIgnore]
    [System.Text.Json.Serialization.JsonIgnore]
    public string Detail { get; }

    /// <summary>
    /// Returns an exception that is safe to attach as an inner exception or to log. The constructors call this
    /// themselves, so a raw provider exception can never end up inside a <see cref="MessageException"/>: a
    /// <see cref="MessageException"/> (already redacted) is returned as is; any other exception becomes a copy that
    /// carries its type name, the redacted message and its stack frames (which hold no recipient data), with no
    /// inner chain; null stays null.
    /// </summary>
    /// <param name="error">The provider or transport exception.</param>
    public static Exception? Sanitize(Exception? error) => error switch
    {
        null => null,
        MessageException => error,
        SanitizedInnerException => error,
        _ => new SanitizedInnerException(error.GetType().Name, MessageRedaction.Redact(error.Message), error.StackTrace),
    };

    /// <summary>
    /// Never walks into a non-<see cref="MessageException"/> inner exception: its message is redacted, so logs and
    /// error rendering cannot carry recipient data, one-time codes or provider text.
    /// </summary>
    public override string ToString()
    {
        var text = GetType().FullName + ": " + Message;
        if (InnerException != null)
        {
            text += " ---> " + (InnerException is MessageException or SanitizedInnerException
                ? InnerException.ToString()
                : InnerException.GetType().FullName + ": " + MessageRedaction.Redact(InnerException.Message));
        }

        if (StackTrace != null)
        {
            text += Environment.NewLine + StackTrace;
        }

        return string.IsNullOrEmpty(Detail) ? text : text + Environment.NewLine + "Detail: " + Detail;
    }

    /// <summary>The HTTP status Core's error handling renders for an error code (ADR 0007).</summary>
    private static HttpStatusCode StatusFor(string? code) => code switch
    {
        MessagingErrorCodes.NoRecipients => HttpStatusCode.BadRequest,
        MessagingErrorCodes.ImapFolderNotFound => HttpStatusCode.NotFound,
        MessagingErrorCodes.EmailSendFailed or MessagingErrorCodes.TextSendFailed or MessagingErrorCodes.NotificationFailed
            or MessagingErrorCodes.QueueSendFailed => HttpStatusCode.BadGateway,
        MessagingErrorCodes.NotificationProvidersNotFound or "MESSAGING_TIMEOUT" => HttpStatusCode.ServiceUnavailable,
        _ => HttpStatusCode.InternalServerError,
    };

    private static string SafeText(string? code) => code switch
    {
        MessagingErrorCodes.NotificationProvidersNotFound => "No notification provider is available.",
        MessagingErrorCodes.NotificationFailed => "The notification could not be delivered.",
        MessagingErrorCodes.EmailSendFailed => "The email could not be sent.",
        MessagingErrorCodes.TextSendFailed => "The text message could not be sent.",
        MessagingErrorCodes.NoRecipients => "The message has no recipients.",
        MessagingErrorCodes.ImapFolderNotFound => "The mail folder was not found.",
        MessagingErrorCodes.QueueSendFailed => "The message could not be queued.",
        "MESSAGING_TIMEOUT" => "The messaging provider did not answer in time.",
        _ => GenericText,
    };
}
