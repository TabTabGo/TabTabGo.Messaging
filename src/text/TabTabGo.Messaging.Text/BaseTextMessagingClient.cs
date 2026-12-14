using Microsoft.Extensions.Logging;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Text;

/// <summary>
/// Base class of the text providers. A provider implements <see cref="SendText"/>; <see cref="SendMessage"/> and
/// <see cref="Broadcast"/> return true on success and throw <see cref="MessageException"/> on failure, whether or not an
/// <see cref="IMessageService{TMessage}"/> is registered.
/// </summary>
public abstract class BaseTextMessagingClient : ITextMessagingClient
{
    /// <summary>The logger. Never log bodies, numbers or provider text.</summary>
    protected readonly ILogger<BaseTextMessagingClient> _logger;

    /// <summary>The optional persistence port.</summary>
    protected readonly IMessageService<TextMessage>? _messageService;

    /// <summary>Creates the client.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="messageService">Optional persistence of the message and its status.</param>
    public BaseTextMessagingClient(ILogger<BaseTextMessagingClient> logger,
        IMessageService<TextMessage>? messageService = null)
    {
        _logger = logger;
        _messageService = messageService;
    }

    /// <inheritdoc />
    public abstract Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
        ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null,
        string? from = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends <paramref name="message"/> to the phone numbers of its recipients from the phone number of its first sender (or
    /// the provider's configured sender).
    /// </summary>
    /// <returns>True when the provider accepted the message.</returns>
    /// <exception cref="MessageException"><c>MESSAGING_NO_RECIPIENTS</c> (400), <c>MESSAGING_TEXT_SEND_FAILED</c> (502) or the provider's own code.</exception>
    public virtual Task<bool> SendMessage(TextMessage message, CancellationToken cancellationToken = default(CancellationToken)) =>
        SendCore(message, true, cancellationToken);

    /// <summary>Sends like <see cref="SendMessage"/>; the message service is used only when <paramref name="saveMessage"/> is true.</summary>
    public virtual Task<bool> Broadcast(TextMessage message, bool saveMessage = true, CancellationToken cancellationToken = default) =>
        SendCore(message, saveMessage, cancellationToken);

    /// <summary>Text messages cannot be edited after sending.</summary>
    /// <exception cref="NotSupportedException">Always.</exception>
    public virtual Task<bool> UpdateMessage(Guid messageId, TextMessage message, CancellationToken cancellationToken = default) =>
        Task.FromException<bool>(new NotSupportedException("Text messages cannot be edited after sending"));

    // The failure status is written with CancellationToken.None (the caller's token may be the reason for the failure), and a
    // status service that throws must not replace the exception the caller is about to receive.
    private async Task RecordFailAsync(TextMessage message)
    {
        try
        {
            await _messageService!.UpdateStatus(MessageEvent.Fail, message, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception statusError)
        {
            _logger.LogError("Could not record the Fail status of message {MessageId}: {ExceptionType}", message.Id, statusError.GetType().Name);
        }
    }

    private async Task<bool> SendCore(TextMessage message, bool save, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var numbers = message.Recipients?.Where(r => !string.IsNullOrWhiteSpace(r.PhoneNumber)).Select(r => r.PhoneNumber!).ToList();
        if (numbers == null || numbers.Count == 0)
        {
            throw new MessageException("The text message has no recipients", MessagingErrorCodes.NoRecipients);
        }

        var record = save && _messageService != null;
        var from = message.Senders?.FirstOrDefault()?.PhoneNumber;
        if (record && (message.Id == Guid.Empty || !await _messageService!.Exists(message.Id, cancellationToken).ConfigureAwait(false)))
        {
            // A message that is already stored (a re-send) is not created again: that would duplicate its row.
            message = await _messageService!.Create(message, cancellationToken).ConfigureAwait(false);
        }

        var streams = new List<Stream>();
        try
        {
            var files = message.Files?.Select(f =>
            {
                var stream = f.GetStream();
                streams.Add(stream);
                return new KeyValuePair<string, Stream>(f.FileName ?? string.Empty, stream);
            }).ToList();

            var result = await SendText(numbers, message.Body ?? string.Empty, message.ContentType, files, from, cancellationToken).ConfigureAwait(false);
            if (result is { Succeeded: false })
            {
                throw new MessageException("The provider reported a failed send", MessageException.Sanitize(result.Exception), MessagingErrorCodes.TextSendFailed);
            }

            if (record)
            {
                await _messageService!.UpdateStatus(MessageEvent.Sent, message, cancellationToken).ConfigureAwait(false);
            }

            _logger.LogTrace("Message {MessageId} sent to {RecipientCount} recipients", message.Id, numbers.Count);
            return true;
        }
        catch (OperationCanceledException)
        {
            // A cancelled send is a failed send: the row must not stay at Created (the same as email). Recorded with CancellationToken.None, then the
            // cancellation propagates unwrapped.
            if (record)
            {
                await RecordFailAsync(message).ConfigureAwait(false);
            }

            throw;
        }
        catch (Exception ex)
        {
            // A MessageException is already redacted (its text is safe to log); any other exception can carry the number or
            // the body, so only its type is logged.
            if (ex is MessageException messageException)
            {
                _logger.LogError("Error sending message {MessageId} to {RecipientCount} recipients: {ErrorCode} {Error}", message.Id, numbers.Count,
                    messageException.ErrorCode, messageException.ToString());
            }
            else
            {
                _logger.LogError("Error sending message {MessageId} to {RecipientCount} recipients: {ExceptionType}", message.Id, numbers.Count, ex.GetType().Name);
            }

            if (record)
            {
                await RecordFailAsync(message).ConfigureAwait(false);
            }

            if (ex is MessageException)
            {
                throw;
            }

            throw new MessageException("The text message could not be sent", ex, MessagingErrorCodes.TextSendFailed);
        }
        finally
        {
            foreach (var stream in streams)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
