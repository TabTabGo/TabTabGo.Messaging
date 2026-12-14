namespace TabTabGo.Messaging.Enums
{
    /// <summary>The status of a stored message.</summary>
    public enum MessageStatus
    {
        /// <summary>The message is being written.</summary>
        Writing = 5001,
        /// <summary>The message is a draft.</summary>
        Draft= 5005,
        /// <summary>The message was sent.</summary>
        Sent = 5010,
       
        /// <summary>The send failed.</summary>
        Failed =5040,
        /// <summary>The message waits to be received.</summary>
        AwaitingReceiving = 5051,
        /// <summary>The message was received.</summary>
        Received = 5055,
        /// <summary>The message was updated.</summary>
        Updated = 5060,
        /// <summary>The message was deleted.</summary>
        Deleted = 5070,
        /// <summary>The message was read.</summary>
        Read = 5080

    }
}