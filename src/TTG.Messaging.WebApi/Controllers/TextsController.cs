using TTG.Messaging.Entities;
using TTG.Messaging.Services;
using Microsoft.Extensions.Logging;
using TTG.Core.Data.Repository;
using TTG.Core.Services;
using TTG.Core.WebApi.Controllers;
using TTG.Messaging.Models;

namespace TTG.Messaging.WebApi
{
    public class TextsController : ControllerMessagesBase<TextMessage, IMessageService<TextMessage>>
    {
        public TextsController(IMessageService<TextMessage> service, ILogger<ControllerWriteNReadBase<TextMessage, long, IMessageService<TextMessage>>> logger, IMessageClient<TextMessage> messageClient, IDbProvider provider, IParseClaimsPrincipal parseClaimsPrincipal = null) : base(service, logger, messageClient, provider, parseClaimsPrincipal)
        {
        }
    }
}
