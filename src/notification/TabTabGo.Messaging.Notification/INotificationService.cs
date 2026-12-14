using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Notification
{
    /// <summary>A push provider (Expo, ...). The manager picks it by <see cref="Provider"/>.</summary>
    public interface INotificationProvider
    {
        /// <summary>The provider name, matched ordinally and case-insensitively against <c>MobileParticipant.NotificationProvider</c>.</summary>
        string Provider { get;  }
        /// <summary>Pushes the message and returns exactly one result per device.</summary>
        Task<IDictionary<MobileParticipant, MessageResult>> PushNotification(IEnumerable<MobileParticipant> users, 
            NotificationMessage message, CancellationToken cancellationToken = default);

    }

}
