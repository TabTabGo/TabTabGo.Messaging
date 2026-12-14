using MailKit.Net.Imap;

namespace TabTabGo.Messaging.Email.Imap;

/// <summary>Creates the MailKit client an <see cref="ImapEmailMessagingClient"/> uses for its whole life.</summary>
public interface IImapClientFactory
{
    /// <summary>Creates a new, unconnected client.</summary>
    IImapClient Create();
}

/// <summary>The default factory: a plain MailKit <see cref="ImapClient"/>.</summary>
public sealed class ImapClientFactory : IImapClientFactory
{
    /// <inheritdoc />
    public IImapClient Create() => new ImapClient();
}
