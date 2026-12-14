namespace TabTabGo.Messaging.Models;

/// <summary>The outcome of one send.</summary>
public class MessageResult
{
    /// <summary>The provider's identifier of the sent message (or messages).</summary>
    public object? IdentifierToken { get; set; }

    /// <summary>True when the provider accepted the message.</summary>
    public bool Succeeded { get; set; }

    /// <summary>A short error code when the send failed.</summary>
    public string? ErrorCode { get; set; }

    /// <summary>A client-safe error text when the send failed (never provider text, bodies, numbers or addresses).</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>The failure, for server-side use; never serialised.</summary>
    [Newtonsoft.Json.JsonIgnore]
    [System.Text.Json.Serialization.JsonIgnore]
    public Exception? Exception { get; set; }

    /// <summary>Provider specific values.</summary>
    [Newtonsoft.Json.JsonExtensionData]
    [System.Text.Json.Serialization.JsonExtensionData]
    public IDictionary<string, object>? Properties { get; set; }
}
