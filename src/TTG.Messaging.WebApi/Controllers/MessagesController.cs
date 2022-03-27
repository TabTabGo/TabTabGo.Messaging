using Microsoft.AspNetCore.Authorization;
using System;
using TTG.Messaging.Entities;
using TTG.Messaging.Services;
using Microsoft.Extensions.Logging;
using TTG.Core.Data.Repository;
using TTG.Core.Services;
using TTG.Core.WebApi.Controllers;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TTG.Core.Services.ViewModels;
using Newtonsoft.Json.Linq;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNet.OData.Query;
using System.Linq;
using TTG.Messaging.Enums;
using TTG.Messaging.Models;

namespace TTG.Messaging.WebApi
{
    public class MessagesController : ControllerMessagesBase<Message, IMessageService<Message>>
    {
        public MessagesController(IMessageService<Message> service, ILogger<ControllerWriteNReadBase<Message, long, IMessageService<Message>>> logger, IDbProvider provider, IParseClaimsPrincipal parseClaimsPrincipal = null) : base(service, logger, null, provider, parseClaimsPrincipal)
        {
        }
        

        [HttpPost]
        [Route("Send/{type}")]
        [Authorize(Policy = "SendingMessage")]
        public async Task<IActionResult> SendMessageByType(MessageType type, Message message, CancellationToken cancellationToken)
        {
            message.Type = type;
            try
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
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to send {type.ToString()} message");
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
        [Route("Replay/{type}/{messageId}")]
        [Authorize(Policy = "SendingMessage")]
        public async Task<IActionResult> ReplayToMessageByType(long messageId, MessageType type, Message replayMessage, CancellationToken cancellationToken)
        {
            replayMessage.Type = type;
            try
            {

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
                _logger.LogError(ex, $"Failed to replay {type.ToString()} message");
                return ReturnResponseResult(new ResponseViewModel
                {
                    Succeeded = false,
                    Code = "REPLAY_MESSAGE_FAILED",
                    StatusCode = 500,
                    Exception = ex
                });
            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="query"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("{type}")]
        [Authorize(Policy = "InternalMessagingRead")]
        public virtual Task<PageList<object>> GetByType(MessageType type, ODataQueryOptions<Message> query, CancellationToken cancellationToken = default(CancellationToken))
        {
            return _currentService.Get(query, fixCriteria: m => m.Type == type, cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="query"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("{type}/Views")]
        [Authorize(Policy = "MessagingRead")]
        public virtual Task<PageList<object>> GetViewModelsByType(MessageType type, ODataQueryOptions<Message> query, CancellationToken cancellationToken = default(CancellationToken))
        {
            return _currentService.GetViewModels(query, fixCriteria: m => m.Type == type, cancellationToken: cancellationToken);
        }


        /// <summary>
        /// 
        /// </summary>
        /// <param name="query"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("{type}/me")]
        [Authorize(Policy = "InternalMessagingRead")]
        public virtual Task<PageList<object>> GetMyMessagesByType(MessageType type, ODataQueryOptions<Message> query, CancellationToken cancellationToken = default(CancellationToken))
        {
            return _currentService.Get(query,
                fixCriteria: m => m.Type == type
                && (m.Participants.Count(p => p.Type == ParticipantType.Recipient) == 0 || m.Participants.Any(p => p.PersonId == (int)CurrentUser.UserId))
                , cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="query"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("{type}/me/Views")]
        [Authorize]
        public virtual Task<PageList<object>> GetMyMessageViewModelsByType(MessageType type, ODataQueryOptions<Message> query, CancellationToken cancellationToken = default(CancellationToken))
        {
            return _currentService.GetViewModels(query,
                fixCriteria: m => m.Type == type
               && (m.Participants.Count(p => p.Type == ParticipantType.Recipient) == 0 || m.Participants.Any(p => p.PersonId == (int)CurrentUser.UserId))
               , cancellationToken: cancellationToken);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="id"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("{type}/{id}/View")]
        public virtual async Task<IActionResult> GetViewModelByType(MessageType type, long id, [FromQuery] DateTimeOffset? lastUpdatedDate = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }
            if (!await _currentService.Exists(type, id, cancellationToken))
            {
                return NotFound();
            }

            var detail = await _currentService.GetViewModel(id, lastUpdatedDate, fixCriteria: m => m.Type == type, cancellationToken: cancellationToken);
            return Ok(detail);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="id"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpGet]
        [Route("{type}/{id}")]
        [Authorize(Policy = "InternalMessagingRead")]
        public virtual async Task<IActionResult> GetByType(MessageType type, long id, [FromQuery] DateTimeOffset? lastUpdatedDate = null, [FromQuery] string expand = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }
            if (!await _currentService.Exists(type, id, cancellationToken))
            {
                return NotFound();
            }

            var detail = await _currentService.Get(id, lastUpdatedDate, expand != null ? expand.Split(',') : null, fixCriteria: m => m.Type == type, cancellationToken: cancellationToken);
            return Ok(detail);
        }


        [HttpPost]
        [Route("{type}/Export/{exportType}")]
        [Authorize(Policy = "InternalMessagingRead")]
        public async virtual Task<IActionResult> ExportByType(MessageType type, [FromRoute] ExportType exportType, ODataQueryOptions<Message> query, [FromBody] ExportConfiguration export = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (export == null)
            {
                export = new ExportConfiguration();
            }
            if (string.IsNullOrEmpty(export.FileName))
            {
                export.FileName = $"{type.ToString()}_{DateTime.UtcNow.ToString("yyyyMMdd")}.csv";
            }

            export.FileType = exportType;
            var stream = await _currentService.ExportFile<object>(export, query, fixCriteria: m => m.Type == type, cancellationToken: cancellationToken);


            return File(stream, "application/octet-stream", export.FileName);
        }

        /// <summary>
        /// Create Entity 
        /// </summary>
        /// <param name="entity"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpPost]
        [Route("{type}")]
        [Authorize(Policy = "MessagingWrite")]
        public virtual async Task<IActionResult> PostByType(MessageType type, [FromBody] Message entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            SetUsername();
            entity.Type = type;
            var newInstance = await _currentService.Create(entity, cancellationToken);
            return Created("", newInstance);
        }

        /// <summary>
        /// Update all Entity Object
        /// </summary>
        /// <param name="id"></param>
        /// <param name="entity"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpPut]
        [Route("{type}/{id}")]
        [Authorize(Policy = "MessagingUpdate")]
        public virtual async Task<IActionResult> PutByType(MessageType type, long id, [FromBody] Message entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }
            if (!await _currentService.Exists(type, id, cancellationToken))
            {
                if (!await _currentService.Exists(id, cancellationToken))
                    return NotFound();
                else
                    return NotFound($"Not found for message type {type.ToString()}");
            }

            SetUsername();
            entity.Type = type;
            var toUpdateInstance = await _currentService.Update(id, entity, cancellationToken);
            return Ok(toUpdateInstance);
        }

        /// <summary>
        /// Update only properties passed to server
        /// </summary>
        /// <param name="id"></param>
        /// <param name="entity"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [HttpPatch]
        [Route("{type}/{id}")]
        [Authorize(Policy = "MessagingUpdate")]
        public virtual async Task<IActionResult> PatchByType(MessageType type, long id, [FromBody] JsonPatchDocument<Message> entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }
            if (!await _currentService.Exists(type, id, cancellationToken))
            {
                if (!await _currentService.Exists(id, cancellationToken))
                    return NotFound();
                else
                    return NotFound($"Not found for message type {type.ToString()}");
            }

            SetUsername();

            var toUpdateInstance = await _currentService.Update(id, entity, cancellationToken);
            return Ok(toUpdateInstance);
        }


        [HttpPatch]
        [Route("{type}/{id}/Json")]
        [Authorize(Policy = "MessagingUpdate")]
        public virtual async Task<IActionResult> PatchJsonByType(MessageType type, long id, [FromBody] JObject entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }
            if (!await _currentService.Exists(type, id, cancellationToken))
            {
                if (!await _currentService.Exists(id, cancellationToken))
                    return NotFound();
                else
                    return NotFound($"Not found for message type {type.ToString()}");
            }

            SetUsername();
            var toUpdateInstance = await _currentService.Update(id, entity, cancellationToken);
            return Ok(toUpdateInstance);
        }
    }
}
