using MailKit.Net.Smtp;

namespace TabTabGo.Messaging.Email.Smtp;

/// <summary>Creates the MailKit client used for one send. The send disposes it.</summary>
public interface ISmtpClientFactory
{
    /// <summary>Creates a new, unconnected client.</summary>
    ISmtpClient Create();
}

/// <summary>The default factory: a plain MailKit <see cref="SmtpClient"/>.</summary>
public sealed class SmtpClientFactory : ISmtpClientFactory
{
    /// <inheritdoc />
    public ISmtpClient Create() => new SmtpClient();
}
