namespace TabTabGo.Messaging.Enums;

/// <summary>A status event recorded through <see cref="IMessageService{TMessage}.UpdateStatus"/>.</summary>
public enum MessageEvent
{
    /// <summary>The message is being written.</summary>
    Write = 5001,
    /// <summary>The message was created and is about to be sent.</summary>
    Draft = 5005,
    /// <summary>The provider accepted the message.</summary>
    Sent = 5010,
    /// <summary>The send failed.</summary>
    Fail = 5040,
    /// <summary>The message was received (the spelling is kept for compatibility).</summary>
    Recieve = 5050,
    /// <summary>The message was updated.</summary>
    Update = 5060,
    /// <summary>The message was deleted.</summary>
    Delete = 5070,
    /// <summary>The message was read.</summary>
    Read = 5080,
    /// <summary>The message is being processed.</summary>
    Process = 5081,
    /// <summary>The message is sent again.</summary>
    Resend = 5015,
    /// <summary>The message is replayed.</summary>
    Replay = 5020
}