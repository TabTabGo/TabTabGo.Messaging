using TTG.Messaging.Entities;
using TTG.Messaging.Services;
using Microsoft.Extensions.Logging;
using TTG.Core.Data.Repository;
using TTG.Core.Services;
using TTG.Core.WebApi.Controllers;
using TTG.Messaging.Models;

namespace TTG.Messaging.WebApi
{
    public class EmailsController : ControllerMessagesBase<EmailMessage, IMessageService<EmailMessage>>
    {
        public EmailsController(IMessageService<EmailMessage> service, ILogger<ControllerWriteNReadBase<EmailMessage, long, IMessageService<EmailMessage>>> logger, IMessageClient<EmailMessage> messageClient, IDbProvider provider, IParseClaimsPrincipal parseClaimsPrincipal = null) : base(service, logger, messageClient, provider, parseClaimsPrincipal)
        {
        }
    }
}
