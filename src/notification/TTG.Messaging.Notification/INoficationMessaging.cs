using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using TTG.Messaging.Enums;
using TTG.Messaging.Models;

namespace TTG.Messaging.Notification;

public interface INotificationMessaging : IMessageClient<NotificationMessage>
{
    Task<bool> Notify(MobileParticipant toUser,
        string body,
        string title,
        MessagePriority messagePriority = MessagePriority.Normal,
        IDictionary<string, object> data = null,
        bool save = true,
        string? referenceType = null,
        string? referenceNo = null,
        CancellationToken cancellationToken = default);

    Task<bool> Notify(IEnumerable<MobileParticipant> toUsers,
        string body,
        string title,
        MessagePriority messagePriority = MessagePriority.Normal,
        IDictionary<string, object> data = null,
        bool save = true,
        string? referenceType = null,
        string? referenceNo = null,
        CancellationToken cancellationToken = default);

    Task<bool> Broadcast(string body,
        string title,
        MessagePriority messagePriority = MessagePriority.Normal,
        IDictionary<string, object> data = null,
        CancellationToken cancellationToken = default);
}