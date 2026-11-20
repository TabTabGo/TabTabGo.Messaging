namespace TabTabGo.Messaging.Email.SendGrid;

/// <summary>SendGrid options. <c>ApiKey</c> comes from your secret store.</summary>
public class SendGridConfiguration : EmailConfiguration
{
    /// <summary>The SendGrid API key (from your secret store).</summary>
    public string? ApiKey { get; set; }
    /// <summary>The API version; empty uses the library default.</summary>
    public string? Version { get; set; }
    /// <summary>The API URL path; empty uses the library default.</summary>
    public string? UrlPath { get; set; }
    /// <summary>Rewrite links for click tracking in HTML bodies.</summary>
    public bool EnableClickTracking { get; set; }
    /// <summary>Rewrite links for click tracking in text bodies.</summary>
    public bool EnableTextClickTracking { get; set; }
}