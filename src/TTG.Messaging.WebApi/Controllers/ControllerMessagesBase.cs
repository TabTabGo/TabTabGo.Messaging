using TTG.Core.WebApi.Controllers;
using TTG.Messaging.Entities;
using TTG.Messaging.Services;
using TTG.Core.WebApi;
using Microsoft.Extensions.Logging;
using TTG.Core.Data.Repository;
using TTG.Core.Services;
using Microsoft.AspNet.OData.Query;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.AspNetCore.Mvc;
using TTG.Core.Services.ViewModels;
using Newtonsoft.Json.Linq;
using Microsoft.AspNetCore.JsonPatch;
using System.Collections.Generic;
using System;
using System.Linq;
using Microsoft.AspNetCore.Authorization;
using TTG.Messaging.Enums;
using TTG.Messaging.Models;

namespace TTG.Messaging.WebApi
{

    public class ControllerMessagesBase<TMessage, TMessageService> : ControllerWriteNReadBase<TMessage, long, TMessageService> where TMessage : Message where TMessageService : IMessageService<TMessage>
    {
        private readonly IMessageClient<TMessage> _messageClient;
        public ControllerMessagesBase(TMessageService service,
            ILogger<ControllerWriteNReadBase<TMessage, long, TMessageService>> logger,
            IMessageClient<TMessage> messageClient,
            IDbProvider provider,
            IParseClaimsPrincipal parseClaimsPrincipal = null) : base(service, logger, provider, parseClaimsPrincipal)
        {
            _messageClient = messageClient;
        }



        [HttpGet]
        [Route("")]
        [Authorize(Policy = "InternalMessagingRead")]
        public override Task<PageList<object>> Get(ODataQueryOptions<TMessage> query, CancellationToken cancellationToken = default)
        {
            return base.Get(query, cancellationToken);
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="query"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("Views")]
        [Authorize(Policy = "MessagingRead")]
        public override Task<PageList<object>> GetViewModels(ODataQueryOptions<TMessage> query, CancellationToken cancellationToken = default(CancellationToken))
        {
            //TODO return only that do not have 
            return _currentService.GetViewModels(query, fixCriteria: m => m.Participants.Count(p => p.Type == ParticipantType.Recipient) == 0, cancellationToken: cancellationToken);
        }


        /// <summary>
        /// 
        /// </summary>
        /// <param name="query"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("me")]
        [Authorize]
        [Authorize(Policy = "InternalMessagingRead")]
        public virtual Task<PageList<object>> GetMyMessages(ODataQueryOptions<TMessage> query, CancellationToken cancellationToken = default(CancellationToken))
        {
            return _currentService.Get(query,
                fixCriteria: m => (m.Participants.Count(p => p.Type == ParticipantType.Recipient) == 0 || m.Participants.Any(p => p.PersonId == (int)CurrentUser.UserId))
                , cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="query"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("me/Views")]
        [Authorize]
        public virtual Task<PageList<object>> GetMyMessageViewModelsByType(ODataQueryOptions<TMessage> query, CancellationToken cancellationToken = default(CancellationToken))
        {
            return _currentService.GetViewModels(query,
                fixCriteria: m => (m.Participants.Count(p => p.Type == ParticipantType.Recipient) == 0 || m.Participants.Any(p => p.PersonId == (int)CurrentUser.UserId))
               , cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="id"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("{id}/View")]
        [Authorize(Policy = "MessagingRead")]
        public override Task<IActionResult> GetViewModel(long id, [FromQuery] DateTimeOffset? lastUpdatedDate = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            return base.GetViewModel(id, lastUpdatedDate, cancellationToken);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="id"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("{id}")]
        [Authorize(Policy = "InternalMessagingRead")]
        public override Task<IActionResult> Get(long id, [FromQuery] DateTimeOffset? lastUpdatedDate = null, [FromQuery] string expand = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            return base.Get(id, lastUpdatedDate, expand, cancellationToken);
        }


        [HttpPost]
        [Route("Export/{exportType}")]
        [Authorize(Policy = "MessagingWrite")]
        public override  Task<IActionResult> Export( [FromRoute] ExportType exportType, ODataQueryOptions<TMessage> query, [FromBody] ExportConfiguration export = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            return base.Export(exportType, query, export, cancellationToken);
        }

        /// <summary>
        /// Create Entity 
        /// </summary>
        /// <param name="entity"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpPost]
        [Route("")]
        [Authorize(Policy = "MessagingWrite")]
        public override Task<IActionResult> Post([FromBody] TMessage entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            return base.Post(entity, cancellationToken);
        }

        /// <summary>
        /// Update all Entity Object
        /// </summary>
        /// <param name="id"></param>
        /// <param name="entity"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpPut]
        [Route("{id}")]
        [Authorize(Policy = "MessagingUpdate")]
        public override Task<IActionResult> Put(long id, [FromBody] TMessage entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            return base.Put(id, entity, cancellationToken);
        }

        /// <summary>
        /// Update only properties passed to server
        /// </summary>
        /// <param name="id"></param>
        /// <param name="entity"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpPatch]
        [Route("{id}")]
        [Authorize(Policy = "MessagingUpdate")]
        public override Task<IActionResult> Patch(long id, [FromBody] JsonPatchDocument<TMessage> entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            return base.Patch(id, entity, cancellationToken);
        }


        [HttpPatch]
        [Route("{id}/Json")]
        [Authorize(Policy = "MessagingUpdate")]
        public override Task<IActionResult> PatchJson(long id, [FromBody] JObject entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            return base.PatchJson(id, entity, cancellationToken);
        }

        [HttpPost]
        [Route("Broadcast")]
        [Authorize(Policy = "InternalSendingMessage")]
        public async Task<IActionResult> BroadcastMessage(TMessage message, bool saveMessage = true, CancellationToken cancellationToken = default)
        {

            try
            {
                if (_messageClient != null)
                {
                    var result = await _messageClient.Broadcast(message, saveMessage, cancellationToken);
                    return ReturnResponseResult(result);
                }

                else
                {
                    var newMessage = await _currentService.Create(message, cancellationToken);
                    await _currentService.UpdateStatus(MessageEvent.Send, message, cancellationToken);
                    return ReturnResponseResult(new ResponseViewModel
                    {
                        Succeeded = true,
                        Code = "SEND_MESSAGE_SUCCEEDED",
                        StatusCode = 201,
                        Payload = newMessage
                    });

                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to send {typeof(TMessage).Name} message");
                return ReturnResponseResult(new ResponseViewModel
                {
                    Succeeded = false,
                    Code = "SEND_MESSAGE_FAILED",
                    StatusCode = 500,
                    Exception = ex
                });
            }
        }

        [HttpPost]
        [Route("Send")]
        [Authorize(Policy = "SendingMessage")]
        public async Task<IActionResult> SendMessage(TMessage message, CancellationToken cancellationToken)
        {

            try
            {
                if (_messageClient != null)
                {
                    var result = await _messageClient.SendMessage(message, cancellationToken);
                    return ReturnResponseResult(result);
                }
                else
                {

                    var newMessage = await _currentService.Create(message, cancellationToken);
                    await _currentService.UpdateStatus(MessageEvent.Send, message, cancellationToken);
                    return ReturnResponseResult(new ResponseViewModel
                    {
                        Succeeded = true,
                        Code = "SEND_MESSAGE_SUCCEEDED",
                        StatusCode = 201,
                        Payload = newMessage
                    });

                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to send {typeof(TMessage).Name} message");
                return ReturnResponseResult(new ResponseViewModel
                {
                    Succeeded = false,
                    Code = "SEND_MESSAGE_FAILED",
                    StatusCode = 500,
                    Exception = ex
                });
            }
        }

        [HttpPost]
        [Route("Replay/{messageId}")]
        [Authorize(Policy = "SendingMessage")]
        public async Task<IActionResult> ReplayToMessage(long messageId, TMessage replayMessage, CancellationToken cancellationToken)
        {

            try
            {
                if (_messageClient != null)
                {
                    var result = await _messageClient.UpdateMessage(messageId, replayMessage, MessageEvent.Replay, cancellationToken);
                    return ReturnResponseResult(result);
                }
                else
                {
                    replayMessage.ReplayToMessageId = messageId;
                    var newMessage = await _currentService.Create(replayMessage, cancellationToken);
                    await _currentService.UpdateStatus(MessageEvent.Replay, replayMessage, cancellationToken);
                    return ReturnResponseResult(new ResponseViewModel
                    {
                        Succeeded = true,
                        Code = "REPLAY_MESSAGE_SUCCEEDED",
                        StatusCode = 201,
                        Payload = newMessage
                    });

                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to replay {typeof(TMessage).Name} message");
                return ReturnResponseResult(new ResponseViewModel
                {
                    Succeeded = false,
                    Code = "REPLAY_MESSAGE_FAILED",
                    StatusCode = 500,
                    Exception = ex
                });
            }
        }
    }
}
