namespace TabTabGo.Messaging.Enums;

    /// <summary>The role of a participant in a message.</summary>
    public enum ParticipantType
    {
        /// <summary>No role.</summary>
        Unknown = 0,
        /// <summary>The sender.</summary>
        Sender = 1,
        /// <summary>A recipient (To).</summary>
        Recipient = 2,
        /// <summary>A carbon-copy recipient (Cc).</summary>
        CarbonCopy = 3,
        /// <summary>A blind-carbon-copy recipient (Bcc).</summary>
        BlindCarbonCopy = 4,
        /// <summary>The address replies go to.</summary>
        ReplyTo = 10,
    }
