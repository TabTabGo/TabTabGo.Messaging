using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Email;

/// <summary>
/// Base class of the email providers. A provider implements the one abstract <c>SendEmail</c>; the other overloads and
/// <see cref="SendMessage"/> / <see cref="Broadcast"/> are built on it. <see cref="SendMessage"/> returns true on success and
/// throws <see cref="MessageException"/> on failure, whether or not an <see cref="IMessageService{TMessage}"/> is registered.
/// </summary>
public abstract class BaseEmailMessagingClient : IEmailMessagingClient
{
    /// <summary>The optional persistence port; status events are recorded only when it is set.</summary>
    protected readonly IMessageService<EmailMessage>? _messageService;

    /// <summary>The logger. Never log bodies, subjects, addresses or file content.</summary>
    protected readonly ILogger<BaseEmailMessagingClient> _logger;

    /// <summary>The bound options.</summary>
    protected EmailConfiguration _configuration;

    /// <summary>Creates the client.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="options">The email options.</param>
    /// <param name="messageService">Optional persistence of status events.</param>
    public BaseEmailMessagingClient(ILogger<BaseEmailMessagingClient> logger, IOptions<EmailConfiguration> options,
        IMessageService<EmailMessage>? messageService = null)
    {
        _messageService = messageService;
        _logger = logger;
        _configuration = options.Value;
    }

    /// <inheritdoc />
    public abstract Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
        IEnumerable<MailAddress>? cc, IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml,
        List<KeyValuePair<string, Stream>>? files, MessagePriority messagePriority = MessagePriority.Normal,
        CancellationToken cancellationToken = default(CancellationToken));

    /// <inheritdoc />
    public virtual Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string>? cc,
        IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml,
        List<KeyValuePair<string, Stream>>? files, CancellationToken cancellationToken = default(CancellationToken))
    {
        return SendEmail(new MailAddress(from), to.Select(t => new MailAddress(t)),
            (cc ?? Enumerable.Empty<string>()).Select(t => new MailAddress(t)),
            (bcc ?? Enumerable.Empty<string>()).Select(t => new MailAddress(t)), subject, body, isBodyHtml,
            files, MessagePriority.Normal, cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, string subject,
        string body, bool isBodyHtml, CancellationToken cancellationToken = default(CancellationToken))
    {
        return SendEmail(from, to, Array.Empty<MailAddress>(), Array.Empty<MailAddress>(), subject, body, isBodyHtml, null,
            MessagePriority.Normal, cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<MessageResult> SendEmail(IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
        IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml,
        List<KeyValuePair<string, Stream>>? files, MessagePriority messagePriority = MessagePriority.Normal,
        CancellationToken cancellationToken = default(CancellationToken))
    {
        return SendEmail(ConfiguredFrom(), to, cc, bcc, subject, body, isBodyHtml, files, messagePriority, cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<MessageResult> SendEmail(IEnumerable<MailAddress> to, string subject, string body,
        bool isBodyHtml, CancellationToken cancellationToken = default(CancellationToken))
    {
        return SendEmail(ConfiguredFrom(), to, subject, body, isBodyHtml, cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<MessageResult> SendEmail(IEnumerable<string> to, IEnumerable<string>? cc,
        IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml,
        List<KeyValuePair<string, Stream>>? files, CancellationToken cancellationToken = default(CancellationToken))
    {
        return SendEmail(_configuration.FromEmail!, to, cc, bcc, subject, body, isBodyHtml, files, cancellationToken);
    }

    /// <summary>
    /// Sends <paramref name="message"/> and records <c>Draft</c> then <c>Sent</c> or <c>Fail</c> (once) when a message
    /// service is registered. The sender defaults to the configured <c>FromEmail</c>.
    /// </summary>
    /// <returns>True when the provider accepted the message.</returns>
    /// <exception cref="MessageException"><c>MESSAGING_NO_RECIPIENTS</c> (400) or <c>MESSAGING_EMAIL_SEND_FAILED</c> (502).</exception>
    /// <exception cref="ArgumentException">There is no sender and no configured <c>FromEmail</c>.</exception>
    public virtual Task<bool> SendMessage(EmailMessage message, CancellationToken cancellationToken = default(CancellationToken)) =>
        SendCore(message, _messageService != null, cancellationToken);

    /// <summary>
    /// Sends <paramref name="message"/> like <see cref="SendMessage"/>; status events are recorded only when
    /// <paramref name="saveMessage"/> is true and a message service is registered.
    /// </summary>
    public virtual Task<bool> Broadcast(EmailMessage message, bool saveMessage = true, CancellationToken cancellationToken = default) =>
        SendCore(message, saveMessage && _messageService != null, cancellationToken);

    /// <summary>Email messages cannot be edited after sending.</summary>
    /// <exception cref="NotSupportedException">Always.</exception>
    public virtual Task<bool> UpdateMessage(Guid messageId, EmailMessage message, CancellationToken cancellationToken = default) =>
        Task.FromException<bool>(new NotSupportedException("Email messages cannot be edited after sending"));

    private async Task<bool> SendCore(EmailMessage message, bool record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var sender = message.Senders?.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.Email));
        var from = sender != null ? new MailAddress(sender.Email!, sender.DisplayName) : ConfiguredFrom(nameof(message));
        var recipients = message.Recipients?.Where(r => !string.IsNullOrWhiteSpace(r.Email)).ToList();
        if (recipients == null || recipients.Count == 0)
        {
            throw new MessageException("The email has no recipients", MessagingErrorCodes.NoRecipients);
        }

        var cc = Addresses(message, ParticipantType.CarbonCopy);
        var bcc = Addresses(message, ParticipantType.BlindCarbonCopy);
        if (record)
        {
            await _messageService!.UpdateStatus(MessageEvent.Draft, message, cancellationToken).ConfigureAwait(false);
        }

        var streams = new List<Stream>();
        try
        {
            var files = message.Files?.Select(f =>
            {
                var stream = f.GetStream();
                streams.Add(stream);
                return new KeyValuePair<string, Stream>(string.IsNullOrEmpty(f.FileName) ? "attachment" : f.FileName, stream);
            }).ToList();

            var result = await SendEmail(from, recipients.Select(r => new MailAddress(r.Email!, r.DisplayName)), cc, bcc,
                message.Subject ?? string.Empty, message.Body ?? string.Empty, message.ContentType == ContentType.Html, files,
                message.Priority, cancellationToken).ConfigureAwait(false);

            if (!result.Succeeded)
            {
                // MSG-11: a failed send is never reported as success. Fail is recorded once, by the catch below.
                var providerError = result.Exception;
                throw new MessageException((providerError as MessageException)?.Detail ?? providerError?.Message ?? "Failed to send message",
                    MessageException.Sanitize(providerError), MessagingErrorCodes.EmailSendFailed);
            }

            if (result.IdentifierToken != null)
            {
                message.ExtraProperties["IdentifierToken"] = result.IdentifierToken;
            }

            if (record)
            {
                await _messageService!.UpdateStatus(MessageEvent.Sent, message, cancellationToken).ConfigureAwait(false);
            }

            return true;
        }
        catch (Exception)
        {
            if (record)
            {
                await _messageService!.UpdateStatus(MessageEvent.Fail, message, cancellationToken).ConfigureAwait(false);
            }

            throw;
        }
        finally
        {
            foreach (var stream in streams)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static List<MailAddress> Addresses(EmailMessage message, ParticipantType type) =>
        message.Participants?.Where(p => p.Type == type && !string.IsNullOrWhiteSpace(p.Email))
            .Select(p => new MailAddress(p.Email!, p.DisplayName)).ToList() ?? new List<MailAddress>();

    private MailAddress ConfiguredFrom(string? paramName = null)
    {
        if (string.IsNullOrWhiteSpace(_configuration.FromEmail))
        {
            throw new ArgumentException("The message has no sender and no FromEmail is configured.", paramName ?? nameof(_configuration));
        }

        return new MailAddress(_configuration.FromEmail, _configuration.FromEmailDisplay);
    }
}
