using System.Net.Mail;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using ContentType = TabTabGo.Messaging.Enums.ContentType;
using MessagePriority = TabTabGo.Messaging.Enums.MessagePriority;

namespace TabTabGo.Messaging.Email.Imap;

/// <summary>
/// Read-only IMAP mailbox client over MailKit. Server certificates are validated by the system
/// (<see cref="EmailConfiguration.AllowInvalidCertificates"/> is the explicit opt-out). The client owns one connection and
/// disconnects and disposes it in <see cref="Dispose"/> / <see cref="DisposeAsync"/>. Failures are <see cref="MessageException"/>s.
/// </summary>
public class ImapEmailMessagingClient : BaseEmailMessagingClient, IDisposable, IAsyncDisposable
{
    private readonly IImapClient _imap;
    private readonly EmailConfiguration _config;
    private readonly ILogger<ImapEmailMessagingClient> _imapLogger;
    private int _disposed;

    /// <summary>Creates the client with the default MailKit transport.</summary>
    public ImapEmailMessagingClient(IOptions<EmailConfiguration> configuration, ILogger<ImapEmailMessagingClient> logger,
        IMessageService<EmailMessage>? messageService = null)
        : this(configuration, logger, messageService, new ImapClientFactory())
    {
    }

    /// <summary>Creates the client over a custom <see cref="IImapClientFactory"/> (tests, proxies).</summary>
    public ImapEmailMessagingClient(IOptions<EmailConfiguration> configuration, ILogger<ImapEmailMessagingClient> logger,
        IMessageService<EmailMessage>? messageService, IImapClientFactory clientFactory)
        : base(logger, configuration, messageService)
    {
        ArgumentNullException.ThrowIfNull(clientFactory);
        _config = configuration.Value;
        _imapLogger = logger;
        _imap = clientFactory.Create();
        _imap.ServerCertificateValidationCallback = CertificateValidator;
        _imap.Timeout = (int)Math.Min(int.MaxValue, _config.Timeout.TotalMilliseconds);
    }

    /// <summary>Reads the messages of a folder (newest first by default). Attachments are downloaded unless disabled.</summary>
    public Task<List<ImapEmailMessage>> GetMessages(string folderName, bool downloadAttachments = true, int limit = 0, bool reverseOrder = true) =>
        GetMessages(folderName, downloadAttachments, limit, reverseOrder, CancellationToken.None);

    /// <summary>Reads the messages of a folder; the token cancels the network calls.</summary>
    public async Task<List<ImapEmailMessage>> GetMessages(string folderName, bool downloadAttachments, int limit, bool reverseOrder,
        CancellationToken cancellationToken)
    {
        var folder = await GetFolderAsync(folderName, true, FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);
        IList<UniqueId> allIds;
        if (_imap.Capabilities.Contains(ImapCapability.Sort))
        {
            allIds = await folder.SortAsync(SearchQuery.All, new List<OrderBy> { reverseOrder ? OrderBy.ReverseArrival : OrderBy.Arrival },
                cancellationToken).ConfigureAwait(false);
        }
        else
        {
            // MSG-34: SORT is an extension (Gmail and others lack it): search, then order by UID.
            var found = await folder.SearchAsync(SearchQuery.All, cancellationToken).ConfigureAwait(false);
            allIds = (reverseOrder ? found.OrderByDescending(u => u.Id) : found.OrderBy(u => u.Id)).ToList();
        }

        var workingIds = limit > 0 ? allIds.Take(limit).ToList() : allIds.ToList();
        var messages = new List<ImapEmailMessage>();
        if (workingIds.Count > 0)
        {
            var summaries = await folder.FetchAsync(workingIds,
                MessageSummaryItems.UniqueId | MessageSummaryItems.Envelope | MessageSummaryItems.BodyStructure,
                cancellationToken).ConfigureAwait(false);
            // The server answers in sequence order: put the messages back in the requested order.
            var order = workingIds.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
            foreach (var summary in summaries.OrderBy(s => order.GetValueOrDefault(s.UniqueId, int.MaxValue)))
            {
                messages.Add(await ReadMessageAsync(folder, summary, downloadAttachments, cancellationToken).ConfigureAwait(false));
            }
        }

        // Ids and counts only: never addresses or subjects.
        _imapLogger.LogDebug("Got {Count} messages", messages.Count);
        return messages;
    }

    private static async Task<ImapEmailMessage> ReadMessageAsync(IMailFolder folder, IMessageSummary summary, bool downloadAttachments,
        CancellationToken cancellationToken)
    {
        var envelope = summary.Envelope!;
        var from = envelope.From.Mailboxes.Concat(envelope.Sender.Mailboxes)
            .DistinctBy(m => m.Address, StringComparer.OrdinalIgnoreCase)
            .Select(mb => (Participant)new Sender { DisplayName = mb.Name, Email = mb.Address }).ToList();
        var message = new ImapEmailMessage
        {
            UniqueId = new UId { Id = summary.UniqueId.Id, Validity = summary.UniqueId.Validity },
            MessageId = envelope.MessageId,
            CreatedDate = envelope.Date.HasValue ? envelope.Date.Value.ToUniversalTime() : DateTimeOffset.UtcNow,
            From = from,
            ReplyTo = envelope.ReplyTo.Mailboxes.Select(mb => new Participant { DisplayName = mb.Name, Email = mb.Address, Type = ParticipantType.ReplyTo }).ToList(),
            To = envelope.To.Mailboxes.Select(mb => new Recipient { DisplayName = mb.Name, Email = mb.Address }).ToList(),
            Cc = envelope.Cc.Mailboxes.Select(mb => new Participant { DisplayName = mb.Name, Email = mb.Address, Type = ParticipantType.CarbonCopy }).ToList(),
            Bcc = envelope.Bcc.Mailboxes.Select(mb => new Participant { DisplayName = mb.Name, Email = mb.Address, Type = ParticipantType.BlindCarbonCopy }).ToList(),
            Subject = envelope.Subject,
            Size = summary.Size.GetValueOrDefault(),
            ContentType = summary.HtmlBody == null ? ContentType.Text : ContentType.Html,
            AttachmentsCount = summary.Attachments.Count(),
        };

        // MSG-35: attachment-only messages have neither a text nor an HTML body.
        var bodyPart = summary.HtmlBody ?? summary.TextBody;
        message.Body = bodyPart == null
            ? string.Empty
            : (await folder.GetBodyPartAsync(summary.UniqueId, bodyPart, cancellationToken).ConfigureAwait(false) as TextPart)?.Text ?? string.Empty;

        if (message.AttachmentsCount > 0 && downloadAttachments)
        {
            message.Attachments = new List<ImapAttachment>();
            var number = 0;
            foreach (var part in summary.BodyParts.Where(p => p.IsAttachment))
            {
                number++;
                var entity = await folder.GetBodyPartAsync(summary.UniqueId, part, cancellationToken).ConfigureAwait(false);
                using var stream = new MemoryStream();
                var attachment = new ImapAttachment();
                switch (entity)
                {
                    case MimePart mimePart:
                        // MSG-33: the decoded content, not the MIME headers and the transfer-encoded body.
                        await mimePart.Content!.DecodeToAsync(stream, cancellationToken).ConfigureAwait(false);
                        attachment.FileName = string.IsNullOrEmpty(mimePart.FileName) ? $"attachment{number}" : mimePart.FileName;
                        attachment.ContentType = mimePart.ContentType.MimeType;
                        break;
                    case MessagePart messagePart:
                        // MSG-39: an attached message is kept as an .eml file.
                        await messagePart.Message!.WriteToAsync(stream, cancellationToken).ConfigureAwait(false);
                        attachment.FileName = $"attachment{number}.eml";
                        attachment.ContentType = "message/rfc822";
                        break;
                    default:
                        continue;
                }

                attachment.Content = stream.ToArray();
                message.Attachments.Add(attachment);
            }
        }

        return message;
    }

    /// <summary>Counts the messages of a folder (the inbox when no name is given).</summary>
    public MailCount GetMessagesCount(string? folderName = null)
    {
        var folder = GetFolder(folderName, true, FolderAccess.ReadOnly);
        return new MailCount { Total = folder.Count, Recent = folder.Recent };
    }

    /// <summary>Moves messages between folders.</summary>
    public Task MoveMessages(UId[] uids, string from, string to) => MoveMessages(uids, from, to, CancellationToken.None);

    /// <summary>Moves messages between folders; the token cancels the network calls.</summary>
    public async Task MoveMessages(UId[] uids, string from, string to, CancellationToken cancellationToken)
    {
        var fromFolder = await GetFolderAsync(from, true, FolderAccess.ReadWrite, cancellationToken).ConfigureAwait(false);
        var toFolder = await GetFolderAsync(to, false, FolderAccess.ReadWrite, cancellationToken).ConfigureAwait(false);
        var ids = uids.Select(uid => new UniqueId(uid.Validity, uid.Id)).ToList();

        await fromFolder.MoveToAsync(ids, toFolder, cancellationToken).ConfigureAwait(false);

        _imapLogger.LogDebug("Moved {Count} messages", ids.Count);
    }

    private IMailFolder GetFolder(string? folderName, bool open, FolderAccess access)
    {
        if (!_imap.IsAuthenticated) Login();
        var wanted = FindFolderSync(folderName) ?? throw NotFound();
        if (!open) return wanted;
        if (!wanted.IsOpen)
        {
            wanted.Open(access);
        }
        else if (wanted.Access != access)
        {
            wanted.Close();
            wanted.Open(access);
        }

        return wanted;
    }

    private async Task<IMailFolder> GetFolderAsync(string? folderName, bool open, FolderAccess access, CancellationToken cancellationToken)
    {
        if (!_imap.IsAuthenticated) await LoginAsync(null, null, cancellationToken).ConfigureAwait(false);
        var wanted = await FindFolderAsync(folderName, cancellationToken).ConfigureAwait(false) ?? throw NotFound();
        if (!open) return wanted;
        if (!wanted.IsOpen)
        {
            await wanted.OpenAsync(access, cancellationToken).ConfigureAwait(false);
        }
        else if (wanted.Access != access)
        {
            await wanted.CloseAsync(false, cancellationToken).ConfigureAwait(false);
            await wanted.OpenAsync(access, cancellationToken).ConfigureAwait(false);
        }

        return wanted;
    }

    private static MessageException NotFound() => new("IMAP folder not found", MessagingErrorCodes.ImapFolderNotFound);

    private static bool IsInbox(string? name) =>
        string.IsNullOrEmpty(name) || string.Equals(name, "inbox", StringComparison.InvariantCultureIgnoreCase);

    private IMailFolder? FindFolderSync(string? folderName)
    {
        if (IsInbox(folderName)) return _imap.Inbox;
        IMailFolder? wanted = null;
        if (_imap.Capabilities.Contains(ImapCapability.SpecialUse) && Enum.TryParse<SpecialFolder>(folderName, out var special))
        {
            wanted = _imap.GetFolder(special);
        }

        return wanted ?? _imap.GetFolder(_imap.PersonalNamespaces[0]).GetSubfolders()
            .FirstOrDefault(f => f.Name.Equals(folderName, StringComparison.InvariantCultureIgnoreCase));
    }

    private async Task<IMailFolder?> FindFolderAsync(string? folderName, CancellationToken cancellationToken)
    {
        if (IsInbox(folderName)) return _imap.Inbox;
        IMailFolder? wanted = null;
        if (_imap.Capabilities.Contains(ImapCapability.SpecialUse) && Enum.TryParse<SpecialFolder>(folderName, out var special))
        {
            wanted = _imap.GetFolder(special);
        }

        if (wanted != null) return wanted;
        var subfolders = await _imap.GetFolder(_imap.PersonalNamespaces[0]).GetSubfoldersAsync(false, cancellationToken).ConfigureAwait(false);
        return subfolders.FirstOrDefault(f => f.Name.Equals(folderName, StringComparison.InvariantCultureIgnoreCase));
    }

    /// <summary>Connects (when needed) and authenticates; the configured user name and password are used when none are given.</summary>
    public void Login(string? username = null, string? password = null)
    {
        if (string.IsNullOrEmpty(username)) username = _config.UserName;
        if (string.IsNullOrEmpty(password)) password = _config.Password;
        if (!_imap.IsConnected) Connect(_config.Server!, _config.ServerPort, SocketOptions(_config));

        try
        {
            _imap.AuthenticationMechanisms?.Remove("XOAUTH2");
            _imap.Authenticate(username!, password!);
            _imapLogger.LogDebug("Authenticated to the IMAP server");
        }
        catch (Exception ex)
        {
            throw new MessageException("IMAP authentication failed", ex, MessagingErrorCodes.ImapLoginFailed);
        }
    }

    private async Task LoginAsync(string? username, string? password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(username)) username = _config.UserName;
        if (string.IsNullOrEmpty(password)) password = _config.Password;
        if (!_imap.IsConnected) await ConnectAsync(_config.Server!, _config.ServerPort, SocketOptions(_config), cancellationToken).ConfigureAwait(false);

        try
        {
            _imap.AuthenticationMechanisms?.Remove("XOAUTH2");
            await _imap.AuthenticateAsync(username!, password!, cancellationToken).ConfigureAwait(false);
            _imapLogger.LogDebug("Authenticated to the IMAP server");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new MessageException("IMAP authentication failed", ex, MessagingErrorCodes.ImapLoginFailed);
        }
    }

    /// <summary>Connects to the server (implicit TLS when <paramref name="useSSL"/> is set, STARTTLS when offered otherwise).</summary>
    public void Connect(string imapHostname, int port, bool useSSL) => Connect(imapHostname, port, Options(useSSL));

    private void Connect(string imapHostname, int port, SecureSocketOptions socketOptions)
    {
        try
        {
            _imap.Connect(imapHostname, port, socketOptions);
            _imapLogger.LogDebug("Connected to the IMAP server ({Security})", socketOptions);
        }
        catch (Exception ex)
        {
            throw new MessageException("Failed to connect to the IMAP server", ex, MessagingErrorCodes.ImapConnectFailed);
        }
    }

    private async Task ConnectAsync(string host, int port, SecureSocketOptions socketOptions, CancellationToken cancellationToken)
    {
        try
        {
            await _imap.ConnectAsync(host, port, socketOptions, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new MessageException("Failed to connect to the IMAP server", ex, MessagingErrorCodes.ImapConnectFailed);
        }
    }

    /// <summary>
    /// The socket options for a configuration: <see cref="EmailConfiguration.Security"/> when it is set (None, StartTls, SslOnConnect;
    /// StartTls is required, never "when available", so a server that does not offer it fails instead of falling back to clear
    /// text); with <see cref="EmailSecurity.Auto"/> <see cref="EmailConfiguration.EnableSSL"/> decides (implicit TLS, or STARTTLS
    /// when available as in 10.0.0).
    /// </summary>
    internal static SecureSocketOptions SocketOptions(EmailConfiguration config) => config.Security switch
    {
        EmailSecurity.None => SecureSocketOptions.None,
        EmailSecurity.StartTls => SecureSocketOptions.StartTls,
        EmailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
        _ => Options(config.EnableSSL),
    };

    private static SecureSocketOptions Options(bool useSsl) => useSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable;

    internal bool CertificateValidator(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors sslPolicyErrors)
    {
        // MSG-32: the system validation decides; AllowInvalidCertificates is an explicit opt-out.
        if (sslPolicyErrors == SslPolicyErrors.None)
        {
            return true;
        }

        if (!_config.AllowInvalidCertificates)
        {
            return false;
        }

        _imapLogger.LogWarning("IMAP server certificate has errors ({SslPolicyErrors}) and AllowInvalidCertificates is set: accepting it",
            sslPolicyErrors);
        return true;
    }

    /// <summary>Test seam (InternalsVisibleTo): a short MailKit timeout, in milliseconds.</summary>
    internal void SetTimeout(int milliseconds) => _imap.Timeout = milliseconds;

    /// <summary>IMAP is read-only: sending is not supported.</summary>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
        IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
        MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default) =>
        Task.FromException<MessageResult>(new NotSupportedException("IMAP is read-only"));

    /// <summary>Disconnects (when connected) and disposes the MailKit client. Safe to call more than once.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        try
        {
            if (_imap.IsConnected) _imap.Disconnect(true);
        }
        catch (Exception ex)
        {
            _imapLogger.LogDebug("IMAP disconnect failed: {ExceptionType}", ex.GetType().Name);
        }
        finally
        {
            _imap.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Disconnects (when connected) and disposes the MailKit client. Safe to call more than once.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        try
        {
            if (_imap.IsConnected) await _imap.DisconnectAsync(true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _imapLogger.LogDebug("IMAP disconnect failed: {ExceptionType}", ex.GetType().Name);
        }
        finally
        {
            _imap.Dispose();
        }

        GC.SuppressFinalize(this);
    }
}
