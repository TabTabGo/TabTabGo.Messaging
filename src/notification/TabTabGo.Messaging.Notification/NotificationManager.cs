using Microsoft.Extensions.Logging;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Notification;

/// <summary>
/// Sends push notifications through the registered <see cref="INotificationProvider"/>s, grouping the devices by provider name
/// (ordinal, case-insensitive). It returns true when at least one device accepted the notification and throws
/// <see cref="MessageException"/> otherwise; the status sequence is <c>Draft</c> then <c>Sent</c> or <c>Fail</c>, recorded once and
/// only when a message service is registered and saving is requested.
/// </summary>
public class NotificationManager : INotificationMessaging
{
    private readonly IEnumerable<INotificationProvider> _notificationProviders;
    private readonly IMessageService<NotificationMessage>? _messageService;
    private readonly ILogger<NotificationManager> _logger;

    /// <summary>Creates the manager.</summary>
    /// <param name="logger">The logger (counts only; never tokens or content).</param>
    /// <param name="notificationProviders">The providers, matched by <see cref="INotificationProvider.Provider"/>.</param>
    /// <param name="messageService">Optional persistence of status events.</param>
    public NotificationManager(
        ILogger<NotificationManager> logger,
        IEnumerable<INotificationProvider> notificationProviders,
        IMessageService<NotificationMessage>? messageService = null)
    {
        _notificationProviders = notificationProviders;
        _logger = logger;
        _messageService = messageService;
    }

    /// <inheritdoc />
    [Obsolete("Broadcast(string, string, ...) has no recipients, so it always throws MESSAGING_NO_RECIPIENTS. Use Notify(...) with recipients or Broadcast(NotificationMessage, ...).")]
    public Task<bool> Broadcast(string body, string title, MessagePriority messagePriority = MessagePriority.Normal,
        IDictionary<string, object>? data = null, CancellationToken cancellationToken = default)
    {
        return SendMessage(new NotificationMessage
        {
            Subject = title,
            Body = body,
            Priority = messagePriority,
            ExtraProperties = ToExtra(data),
        }, false, cancellationToken);
    }

    /// <inheritdoc />
    public virtual Task<bool> Broadcast(NotificationMessage message, bool saveMessage = true, CancellationToken cancellationToken = default)
    {
        return SendMessage(message, saveMessage, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> Notify(MobileParticipant toUser, string body, string title,
        MessagePriority messagePriority = MessagePriority.Normal, IDictionary<string, object>? data = null,
        bool save = true, string? referenceType = null, string? referenceNo = null, CancellationToken cancellationToken = default)
    {
        return Notify(new[] { toUser }, body, title, messagePriority, data, save, referenceType, referenceNo, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> Notify(IEnumerable<MobileParticipant> toUsers, string body, string title,
        MessagePriority messagePriority = MessagePriority.Normal, IDictionary<string, object>? data = null,
        bool save = true, string? referenceType = null, string? referenceNo = null, CancellationToken cancellationToken = default)
    {
        return SendMessage(new NotificationMessage
        {
            Subject = title,
            Body = body,
            Priority = messagePriority,
            ExtraProperties = ToExtra(data),
            ReferenceNo = referenceNo,
            ReferenceType = referenceType,
            Participants = toUsers.Cast<Participant>().ToList(),
        }, save, cancellationToken);
    }

    // A copy: the provider and the message service may add to the bag, and the caller's dictionary must not change.
    private static IDictionary<string, object?> ToExtra(IDictionary<string, object>? data) =>
        data == null ? new Dictionary<string, object?>() : data.ToDictionary(i => i.Key, i => (object?)i.Value);

    /// <inheritdoc />
    public virtual Task<bool> SendMessage(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        return SendMessage(message, true, cancellationToken);
    }

    /// <summary>Notifications cannot be edited after sending.</summary>
    /// <exception cref="NotSupportedException">Always.</exception>
    public virtual Task<bool> UpdateMessage(Guid messageId, NotificationMessage message, CancellationToken cancellationToken = default) =>
        Task.FromException<bool>(new NotSupportedException("Notifications cannot be edited after sending"));

    // The failure status is written with CancellationToken.None (the caller's token may be the reason for the failure), and a
    // status service that throws must not replace the exception the caller is about to receive.
    private async Task RecordFailAsync(NotificationMessage message)
    {
        try
        {
            await _messageService!.UpdateStatus(MessageEvent.Fail, message, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception statusError)
        {
            _logger.LogError("Could not record the Fail status: {ExceptionType}", statusError.GetType().Name);
        }
    }

    private async Task<bool> SendMessage(NotificationMessage message, bool saveMessage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var recipients = message.Participants?.Where(p => p.Type == ParticipantType.Recipient).ToList() ?? new List<Participant>();
        var devices = recipients.OfType<MobileParticipant>().Where(d => !string.IsNullOrEmpty(d.Token)).ToList();
        if (devices.Count < recipients.Count)
        {
            // MSG-54: a recipient that is not a device with a token cannot be pushed to; it is skipped, not fatal.
            _logger.LogDebug("Skipped {Skipped} recipients that are not devices with a token", recipients.Count - devices.Count);
        }

        if (devices.Count == 0)
        {
            throw new MessageException("No notification recipients", MessagingErrorCodes.NoRecipients);
        }

        if (_notificationProviders == null || !_notificationProviders.Any())
        {
            throw new MessageException("No notification providers found", MessagingErrorCodes.NotificationProvidersNotFound);
        }

        var record = saveMessage && _messageService != null;
        if (record)
        {
            await _messageService!.UpdateStatus(MessageEvent.Draft, message, cancellationToken).ConfigureAwait(false);
        }

        var results = new List<KeyValuePair<MobileParticipant, MessageResult>>();
        try
        {
            foreach (var group in devices.GroupBy(d => d.NotificationProvider, StringComparer.OrdinalIgnoreCase))
            {
                var provider = _notificationProviders.FirstOrDefault(p => string.Equals(p.Provider, group.Key, StringComparison.OrdinalIgnoreCase));
                if (provider == null)
                {
                    _logger.LogWarning("No notification provider is registered for {Count} devices", group.Count());
                    continue;
                }

                var pushed = await provider.PushNotification(group.ToArray(), message, cancellationToken).ConfigureAwait(false);
                results.AddRange(pushed);
            }

            // MSG-55: failures are counted whether or not the message is saved.
            var failed = results.Count(r => !r.Value.Succeeded);
            if (record)
            {
                foreach (var result in results)
                {
                    result.Key.ExtraProperties["NotificationResult"] = result.Value;
                }
            }

            if (results.Count == 0)
            {
                throw new MessageException("No notification provider handles the devices", MessagingErrorCodes.NotificationFailed);
            }

            if (failed == results.Count)
            {
                var providerError = results[0].Value.Exception;
                throw new MessageException((providerError as MessageException)?.Detail ?? providerError?.Message ?? $"Notification failed for {failed} devices",
                    MessageException.Sanitize(providerError), MessagingErrorCodes.NotificationFailed);
            }

            if (record)
            {
                await _messageService!.UpdateStatus(MessageEvent.Sent, message, cancellationToken).ConfigureAwait(false);
            }

            return true;
        }
        catch (Exception)
        {
            // Cancellation included (the same as email and text): Fail is recorded with CancellationToken.None, then the original exception propagates unwrapped.
            if (record)
            {
                await RecordFailAsync(message).ConfigureAwait(false);
            }

            throw;
        }
    }
}
