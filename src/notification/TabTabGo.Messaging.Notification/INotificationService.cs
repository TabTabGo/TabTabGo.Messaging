using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Notification
{
    public interface INotificationProvider
    {
        string Provider { get;  }
        Task<IDictionary<MobileParticipant, MessageResult>> PushNotification(IEnumerable<MobileParticipant> users, 
            NotificationMessage message, CancellationToken cancellationToken = default);

    }

}
