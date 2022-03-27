using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using TTG.Messaging.Models;

namespace TTG.Messaging.Notification
{
    public interface INotificationProvider
    {
        string Provider { get;  }
        Task<IDictionary<MobileParticipant, MessageResult>> PushNotification(IEnumerable<MobileParticipant> users, 
            NotificationMessage message, CancellationToken cancellationToken = default);

    }

}
