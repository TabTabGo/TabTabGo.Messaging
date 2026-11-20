namespace TabTabGo.Messaging.Notification.Expo
{
    /// <summary>Expo push options (all have defaults).</summary>
    public class ExpoConfiguration 
    {
        /// <summary>The Expo push endpoint.</summary>
        public string? PushUrl { get; set; } = "https://exp.host/--/api/v2/push/send";
        /// <summary>The receipts endpoint (receipts are not fetched).</summary>
        public string? GetReceiptsUrl { get; set; }
        /// <summary>The time to live in seconds sent when a message has neither <c>ttl</c> nor <c>expiration</c>.</summary>
        public int? DefaultTtl { get; set; } = 60;
        /// <summary>The absolute expiry (UNIX seconds) sent when a message has no <c>expiration</c>.</summary>
        public int? DefaultExpiration { get; set; }
        /// <summary>The batch size of one request (Expo allows 100).</summary>
        public int MaxMessageSendPerRequest { get; set; } = 100;
    }
}
