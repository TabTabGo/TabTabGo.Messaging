using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Notification;

/// <summary>Sends push notifications to devices through the registered providers.</summary>
public interface INotificationMessaging : IMessageClient<NotificationMessage>
{
    /// <summary>Sends a notification to one device. <paramref name="save"/> controls whether status events are recorded.</summary>
    Task<bool> Notify(MobileParticipant toUser,
        string body,
        string title,
        MessagePriority messagePriority = MessagePriority.Normal,
        IDictionary<string, object>? data = null,
        bool save = true,
        string? referenceType = null,
        string? referenceNo = null,
        CancellationToken cancellationToken = default);

    /// <summary>Sends a notification to several devices. <paramref name="save"/> controls whether status events are recorded.</summary>
    Task<bool> Notify(IEnumerable<MobileParticipant> toUsers,
        string body,
        string title,
        MessagePriority messagePriority = MessagePriority.Normal,
        IDictionary<string, object>? data = null,
        bool save = true,
        string? referenceType = null,
        string? referenceNo = null,
        CancellationToken cancellationToken = default);

    /// <summary>Has no recipients, so it always throws; use <c>Notify</c> or <c>Broadcast(NotificationMessage, ...)</c>.</summary>
    [System.Obsolete("Broadcast(string, string, ...) has no recipients, so it always throws MESSAGING_NO_RECIPIENTS. Use Notify(...) with recipients or Broadcast(NotificationMessage, ...).")]
    Task<bool> Broadcast(string body,
        string title,
        MessagePriority messagePriority = MessagePriority.Normal,
        IDictionary<string, object>? data = null,
        CancellationToken cancellationToken = default);
}