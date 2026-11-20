using System;

namespace TabTabGo.Messaging.Exceptions;

/// <summary>
/// Redacted stand-in for a provider or transport exception: the type name and the redacted message, plus the original
/// stack frames (method names and files only) for server-side logs. It has no inner chain.
/// </summary>
internal sealed class SanitizedInnerException : Exception
{
    private readonly string? _stackTrace;

    public SanitizedInnerException(string typeName, string redactedMessage, string? stackTrace)
        : base(typeName + ": " + redactedMessage)
    {
        _stackTrace = stackTrace;
    }

    /// <inheritdoc />
    public override string? StackTrace => _stackTrace;

    /// <inheritdoc />
    public override string ToString() => string.IsNullOrEmpty(_stackTrace) ? Message : Message + Environment.NewLine + _stackTrace;
}
