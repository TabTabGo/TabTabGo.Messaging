namespace TabTabGo.Messaging.Notification.Expo
{
    public class ExpoConfiguration 
    {
        public string? PushUrl { get; set; } = "https://exp.host/--/api/v2/push/send";
        public string? GetReceiptsUrl { get; set; }
        public int? DefaultTtl { get; set; } = 60;
        public int? DefaultExpiration { get; set; }
        public int MaxMessageSendPerRequest { get; set; } = 100;
    }
}
