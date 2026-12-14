using System.Net.Mail;
using MailKit;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using MessagePriority = TabTabGo.Messaging.Enums.MessagePriority;

namespace TabTabGo.Messaging.Email.Smtp;

/// <summary>
/// SMTP over MailKit. Every send uses a fresh client from <see cref="ISmtpClientFactory"/>, connects with strict TLS
/// (<see cref="EmailConfiguration.Security"/>), authenticates only when a user name is set, honours the configured
/// timeout and the cancellation token, and disposes the client. Callbacks passed to a send are local to that send.
/// </summary>
public class SmtpEmailMessagingClient : BaseEmailMessagingClient
{
    private readonly ISmtpClientFactory _clientFactory;
    private readonly ILogger<SmtpEmailMessagingClient> _smtpLogger;

    /// <summary>Not assigned any more: callbacks are local to each send (MSG-19). Kept for source compatibility.</summary>
    public Action<MessageResult>? successCallback { get; set; }

    /// <summary>Not assigned any more: callbacks are local to each send (MSG-19). Kept for source compatibility.</summary>
    public Action<MessageResult>? errorCallback { get; set; }

    /// <summary>The server host name.</summary>
    public string? Host { get; set; }

    /// <summary>The user name; no authentication when empty.</summary>
    public string? Username { get; set; }

    /// <summary>The password.</summary>
    public string? Password { get; set; }

    /// <summary>The configured port (0 selects 465 for <see cref="EmailSecurity.SslOnConnect"/>, 587 for <see cref="EmailSecurity.StartTls"/> and, for <see cref="EmailSecurity.Auto"/>, 587 with SSL and 25 without, per send; this value is never rewritten).</summary>
    public int Port { get; set; }

    /// <summary>Authenticate when <see cref="Username"/> is set. Default true.</summary>
    public bool UseAuthentication { get; set; }

    /// <summary>Creates the client with the default MailKit transport.</summary>
    public SmtpEmailMessagingClient(ILogger<SmtpEmailMessagingClient> logger, IOptions<EmailConfiguration> configuration,
        IMessageService<EmailMessage>? messageService = null)
        : this(logger, configuration, messageService, new SmtpClientFactory())
    {
    }

    /// <summary>Creates the client over a custom <see cref="ISmtpClientFactory"/> (tests, proxies).</summary>
    public SmtpEmailMessagingClient(ILogger<SmtpEmailMessagingClient> logger, IOptions<EmailConfiguration> configuration,
        IMessageService<EmailMessage>? messageService, ISmtpClientFactory clientFactory)
        : base(logger, configuration, messageService)
    {
        ArgumentNullException.ThrowIfNull(clientFactory);
        _clientFactory = clientFactory;
        _smtpLogger = logger;
        var value = configuration.Value;
        Host = value.Server;
        Port = value.ServerPort;
        Username = value.UserName;
        Password = value.Password;
        UseAuthentication = true;
    }

    /// <inheritdoc />
    public override Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string>? cc,
        IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml,
        List<KeyValuePair<string, Stream>>? files, CancellationToken cancellationToken = default)
    {
        return SendEmail(from, to, cc, bcc, subject, body, isBodyHtml, files, null, null, MessagePriority.Normal,
            _configuration.EnableSSL, cancellationToken);
    }

    /// <summary>Sends with reply-to, sender and priority.</summary>
    public Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string>? cc,
        IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
        IEnumerable<string>? replyTo, string? sender, MessagePriority priority, bool enableSSL = true,
        CancellationToken cancellationToken = default)
    {
        return SendEmailInternal(from, to, cc, bcc, subject, body, isBodyHtml, files, replyTo, sender, priority, null, null, null,
            enableSSL, cancellationToken);
    }

    /// <summary>
    /// Sends and reports the outcome to <paramref name="OnSuccess"/> or <paramref name="OnError"/> (this send's own
    /// callbacks); the returned result is the same outcome.
    /// </summary>
    public Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string>? cc,
        IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
        IEnumerable<string>? replyTo, string? sender, MessagePriority priority,
        Action<MessageResult>? OnSuccess, Action<MessageResult>? OnError, object? identifierToken,
        bool enableSSL = true, CancellationToken cancellationToken = default)
    {
        return SendEmailInternal(from, to, cc, bcc, subject, body, isBodyHtml, files, replyTo, sender, priority,
            OnSuccess, OnError, identifierToken, enableSSL, cancellationToken);
    }

    /// <inheritdoc />
    public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, string subject,
        string body, bool isBodyHtml, CancellationToken cancellationToken = default)
    {
        return SendEmailInternal(from, to, null, null, subject, body, isBodyHtml, null, null, null, MessagePriority.Normal,
            null, null, null, _configuration.EnableSSL, cancellationToken);
    }

    /// <inheritdoc />
    public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
        IEnumerable<MailAddress>? cc, IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml,
        List<KeyValuePair<string, Stream>>? files, MessagePriority messagePriority = MessagePriority.Normal,
        CancellationToken cancellationToken = default)
    {
        return SendEmailInternal(from, to, cc, bcc, subject, body, isBodyHtml, files, null, null, messagePriority,
            null, null, null, _configuration.EnableSSL, cancellationToken);
    }

    private Task<MessageResult> SendEmailInternal(string from, IEnumerable<string> to, IEnumerable<string>? cc,
        IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
        IEnumerable<string>? replyTo, string? sender, MessagePriority priority,
        Action<MessageResult>? onSuccess, Action<MessageResult>? onError, object? identifierToken, bool enableSsl,
        CancellationToken cancellationToken)
    {
        return SendEmailInternal(new MailAddress(from), to.Select(e => new MailAddress(e)), cc?.Select(e => new MailAddress(e)),
            bcc?.Select(e => new MailAddress(e)), subject, body, isBodyHtml, files, replyTo, sender, priority, onSuccess, onError,
            identifierToken, enableSsl, cancellationToken);
    }

    private async Task<MessageResult> SendEmailInternal(MailAddress from, IEnumerable<MailAddress> to,
        IEnumerable<MailAddress>? cc, IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml,
        List<KeyValuePair<string, Stream>>? files, IEnumerable<string>? replyTo, string? sender, MessagePriority priority,
        Action<MessageResult>? onSuccess, Action<MessageResult>? onError, object? identifierToken, bool enableSsl,
        CancellationToken cancellationToken)
    {
        var result = new MessageResult { IdentifierToken = identifierToken, Succeeded = true };
        try
        {
            using var mime = Build(from, to, cc, bcc, subject, body, isBodyHtml, files, replyTo, sender, priority);
            var port = Port != 0 ? Port : DefaultPort(enableSsl, _configuration.Security); // a local value: the instance Port is never rewritten (MSG-22)
            using var client = _clientFactory.Create();
            client.Timeout = (int)Math.Min(int.MaxValue, _configuration.Timeout.TotalMilliseconds);
            if (_configuration.AllowInvalidCertificates)
            {
                _smtpLogger.LogWarning("SMTP server certificate validation is disabled (AllowInvalidCertificates)");
                client.ServerCertificateValidationCallback = (_, _, _, _) => true;
            }

            await client.ConnectAsync(Host!, port, Resolve(port, enableSsl, _configuration.Security), cancellationToken).ConfigureAwait(false);
            if (UseAuthentication && !string.IsNullOrEmpty(Username))
            {
                await client.AuthenticateAsync(Username, Password ?? string.Empty, cancellationToken).ConfigureAwait(false);
            }

            await client.SendAsync(mime, cancellationToken).ConfigureAwait(false);

            // The relay has accepted the message: the send is DELIVERED from here on. A QUIT or socket failure while disconnecting must never turn it into a failed
            // send (the caller would retry and the recipient would get a duplicate); `using` disposes the client either way. Type name only: never the message.
            try
            {
                await client.DisconnectAsync(true, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception disconnectError)
            {
                _smtpLogger.LogWarning("SMTP disconnect after a delivered message failed: {ExceptionType}", disconnectError.GetType().Name);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Type name only: the exception text can hold addresses and server replies.
            _smtpLogger.LogError("SMTP send failed: {ExceptionType}", ex.GetType().Name);
            result.Succeeded = false;
            result.ErrorCode = MessagingErrorCodes.EmailSendFailed;
            result.ErrorMessage = "The email could not be sent.";
            result.Exception = new MessageException("SMTP send failed", ex, MessagingErrorCodes.EmailSendFailed);
        }

        (result.Succeeded ? onSuccess : onError)?.Invoke(result);
        return result;
    }

    /// <summary>
    /// The port used when none is configured: 465 for implicit TLS, 587 for STARTTLS, 25 for no encryption. With
    /// <see cref="EmailSecurity.Auto"/> the SSL switch decides (587 with SSL, 25 without).
    /// </summary>
    internal static int DefaultPort(bool enableSsl, EmailSecurity security) => security switch
    {
        EmailSecurity.SslOnConnect => 465,
        EmailSecurity.StartTls => 587,
        EmailSecurity.None => 25,
        _ => enableSsl ? 587 : 25,
    };

    /// <summary>Maps the port, the SSL switch and the configured security to MailKit's socket options (B10-6).</summary>
    internal static SecureSocketOptions Resolve(int port, bool enableSsl, EmailSecurity security) => security switch
    {
        EmailSecurity.None => SecureSocketOptions.None,
        EmailSecurity.StartTls => SecureSocketOptions.StartTls,
        EmailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
        _ => !enableSsl ? SecureSocketOptions.None : port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls,
    };

    private static MimeMessage Build(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
        IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
        IEnumerable<string>? replyTo, string? sender, MessagePriority priority)
    {
        var mime = new MimeMessage { Subject = subject };
        mime.From.Add(Mailbox(from));
        mime.To.AddRange(to.Select(Mailbox));
        if (cc != null) mime.Cc.AddRange(cc.Select(Mailbox));
        if (bcc != null) mime.Bcc.AddRange(bcc.Select(Mailbox));
        if (replyTo != null) mime.ReplyTo.AddRange(replyTo.Select(a => new MailboxAddress(string.Empty, a)));
        if (!string.IsNullOrEmpty(sender)) mime.Sender = new MailboxAddress(string.Empty, sender);
        (mime.Priority, mime.Importance) = priority switch
        {
            MessagePriority.High => (MimeKit.MessagePriority.Urgent, MessageImportance.High),
            MessagePriority.Low => (MimeKit.MessagePriority.NonUrgent, MessageImportance.Low),
            _ => (MimeKit.MessagePriority.Normal, MessageImportance.Normal),
        };

        var builder = new BodyBuilder();
        if (isBodyHtml) builder.HtmlBody = body;
        else builder.TextBody = body;
        foreach (var file in files ?? new List<KeyValuePair<string, Stream>>())
        {
            builder.Attachments.Add(CreateAttachment(file.Value, file.Key));
        }

        mime.Body = builder.ToMessageBody();
        return mime;
    }

    private static MailboxAddress Mailbox(MailAddress address) => new(address.DisplayName, address.Address);

    /// <summary>Copies the stream (from its start when it can seek; any stream otherwise) into an attachment of the MimeKit content type of the file name.</summary>
    internal static MimePart CreateAttachment(Stream inputStream, string filename)
    {
        if (inputStream.CanSeek)
        {
            inputStream.Position = 0;
        }

        var copy = new MemoryStream();
        inputStream.CopyTo(copy);
        copy.Position = 0;
        var part = new MimePart(MimeTypes.GetMimeType(filename)) // falls back to application/octet-stream
        {
            Content = new MimeContent(copy),
            ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
            ContentTransferEncoding = ContentEncoding.Base64,
            FileName = Path.GetFileName(filename),
        };
        return part;
    }
}
