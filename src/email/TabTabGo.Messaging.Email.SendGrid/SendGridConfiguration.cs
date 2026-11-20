namespace TabTabGo.Messaging.Email.SendGrid;

public class SendGridConfiguration : EmailConfiguration
{
    public string? ApiKey { get; set; }
    public string? Version { get; set; }
    public string? UrlPath { get; set; }
    public bool EnableClickTracking { get; set; }
    public bool EnableTextClickTracking { get; set; }
}