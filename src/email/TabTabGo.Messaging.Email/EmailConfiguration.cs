namespace TabTabGo.Messaging.Email;

/// <summary>How the connection to the mail server is secured.</summary>
public enum EmailSecurity
{
    /// <summary>Decided from <see cref="EmailConfiguration.EnableSSL"/> and the port: 465 is implicit TLS, other ports use STARTTLS.</summary>
    Auto,

    /// <summary>No encryption.</summary>
    None,

    /// <summary>The connection starts in clear text and must upgrade with STARTTLS.</summary>
    StartTls,

    /// <summary>The connection is encrypted from the first byte (implicit TLS, port 465).</summary>
    SslOnConnect,
}

/// <summary>Connection settings of an email provider. Credentials come from the host's secret store.</summary>
public class EmailConfiguration
{
    /// <summary>The server host name.</summary>
    public string? Server { get; set; }

    /// <summary>The user name; no authentication is attempted when it is empty.</summary>
    public string? UserName { get; set; }

    /// <summary>The password (from your secret store).</summary>
    public string? Password { get; set; }

    /// <summary>The server port; 0 selects 587 with SSL and 25 without.</summary>
    public int ServerPort { get; set; }

    /// <summary>The default sender address.</summary>
    public string? FromEmail { get; set; }

    /// <summary>The default sender display name.</summary>
    public string? FromEmailDisplay { get; set; }

    /// <summary>Encrypt the connection (see <see cref="Security"/>). Default true.</summary>
    public bool EnableSSL { get; set; } = true;

    /// <summary>Reserved for provider diagnostics.</summary>
    public bool Debug { get; set; } = false;

    /// <summary>Accept invalid server certificates. Default false; a warning is logged when it is used.</summary>
    public bool AllowInvalidCertificates { get; set; } = false;

    /// <summary>The connection security; <see cref="EmailSecurity.Auto"/> follows <see cref="EnableSSL"/> and the port.</summary>
    public EmailSecurity Security { get; set; } = EmailSecurity.Auto;

    /// <summary>The time every network call may take. Default 30 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}
