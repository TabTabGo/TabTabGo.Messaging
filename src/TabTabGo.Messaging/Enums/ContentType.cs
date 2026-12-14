namespace TabTabGo.Messaging.Enums;

    /// <summary>How the body of a message is encoded.</summary>
    public enum ContentType
    {
        /// <summary>Plain text.</summary>
        Text = 1,
        /// <summary>A JSON document.</summary>
        Json = 2,
        /// <summary>An XML document.</summary>
        Xml = 3, 
        /// <summary>HTML.</summary>
        Html = 4,
        /// <summary>Base64 encoded bytes.</summary>
        Base64 = 5,
        /// <summary>Raw bytes.</summary>
        Binary = 6,
    }
