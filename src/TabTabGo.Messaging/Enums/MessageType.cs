namespace TabTabGo.Messaging.Enums;

    /// <summary>The channel of a message.</summary>
    public enum MessageType
    {
        /// <summary>No specific channel.</summary>
        General = 0,
        /// <summary>Email.</summary>
        Email = 1,
        /// <summary>SMS or WhatsApp text.</summary>
        Text = 2,
        /// <summary>Push notification.</summary>
        Notification = 10,
        /// <summary>Conversation message.</summary>
        Conversation = 20,
        /// <summary>Feedback.</summary>
        FeedBack = 30,
        /// <summary>Enquiry.</summary>
        Enquiry = 31
    }
