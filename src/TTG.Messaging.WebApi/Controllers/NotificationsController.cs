using TTG.Messaging.Entities;
using TTG.Messaging.Services;
using Microsoft.Extensions.Logging;
using TTG.Core.Data.Repository;
using TTG.Core.Services;
using TTG.Core.WebApi.Controllers;
using TTG.Messaging.Models;

namespace TTG.Messaging.WebApi
{
    public class NotificationsController : ControllerMessagesBase<NotificationMessage, IMessageService<NotificationMessage>>
    {
        public NotificationsController(IMessageService<NotificationMessage> service, ILogger<ControllerWriteNReadBase<NotificationMessage, long, IMessageService<NotificationMessage>>> logger, IMessageClient<NotificationMessage> messageClient, IDbProvider provider, IParseClaimsPrincipal parseClaimsPrincipal = null) : base(service, logger, messageClient, provider, parseClaimsPrincipal)
        {
        }

    }
}
