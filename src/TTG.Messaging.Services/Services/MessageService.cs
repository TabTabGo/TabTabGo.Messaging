using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TTG.Core.Data.Repository;
using TTG.Core.Extensions;
using TTG.Core.Services;
using TTG.Messaging.Entities;
using TTG.Messaging.Enums;
using TTG.Messaging.Models;
using TTG.Modules.References.Entities;
using TTG.Modules.References.Services.Contract;

namespace TTG.Messaging.Services.Services
{
    public class MessageService<TMessage> : BaseService<TMessage, long>, IMessageService<TMessage> where TMessage : Message
    {
        protected override string[] IncludeProperties => new string[] { "Status", "Participants", "Participants.Person", "Participants.Status" };
        private readonly IEventService<Event> _eventService;
        private readonly IStatusService<Status> _statusService;
        public MessageService(IDbProvider repositoryProvider, ILogger<BaseService<TMessage, long>> logger, IEventService<Event> eventService, IStatusService<Status> statusService) : base(repositoryProvider, logger)
        {
            _eventService = eventService;
            _statusService = statusService;
        }

        protected override long GetKey(TMessage entity) => entity.MessageId;


        protected override Expression<Func<TMessage, bool>> GetKeyPredicate(long id) => (entity) => entity.MessageId == id;

        public override async Task<TMessage> Create(TMessage entity, CancellationToken cancellationToken = default(CancellationToken))
        {
            await CurrentRepository.InsertAsync(entity, cancellationToken);
            CurrentEntity = entity;
            UpdateStatusInternal(MessageEvent.Write, entity);
            await RepositoryProvider.SaveChangesAsync(cancellationToken: cancellationToken);
            return CurrentEntity;
        }
        protected virtual void UpdateStatusInternal(MessageEvent messageEventCode, TMessage message)
        {
            //TODO use ruleEngine

            switch (messageEventCode)
            {
                case MessageEvent.Write:
                    CurrentEntity.StatusId = (int)MessageStatus.Writing;
                    CurrentEntity.Participants?.Foreach(p => p.StatusId = (int)MessageStatus.Writing);
                    break;
                case MessageEvent.Draft:
                    CurrentEntity.StatusId = (int)MessageStatus.Draft;
                    CurrentEntity.Participants?.Foreach(p => p.StatusId = (int)MessageStatus.Draft);
                    break;
                case MessageEvent.Send:
                case MessageEvent.Resend:
                    CurrentEntity.StatusId = (int)MessageStatus.Sent;
                    CurrentEntity.Senders?.Foreach(p => p.StatusId = (int)MessageStatus.Sent);
                    CurrentEntity.Participants?.Where(p => p.Type != ParticipantType.Sender).Foreach(p => p.StatusId = (int)MessageStatus.AwaitingReceiving);
                    break;
                case MessageEvent.Recieve:
                    CurrentEntity.StatusId = (int)MessageStatus.Sent;
                    if (message.Participants == null)
                        CurrentEntity.Participants?.Where(p => p.Type != ParticipantType.Sender).Foreach(p => p.StatusId = (int)MessageStatus.Recieved);
                    else
                        CurrentEntity.Participants?
                            .Where(p => p.Type != ParticipantType.Sender && message.Participants.Any(np => np.PersonId == p.PersonId))
                            .Foreach(p => p.StatusId = (int)MessageStatus.Recieved);
                    break;
                case MessageEvent.Read:
                    if (message.Participants == null)
                        CurrentEntity.Participants?.Where(p => p.Type != ParticipantType.Sender).Foreach(p => p.StatusId = (int)MessageStatus.Read);
                    else
                        CurrentEntity.Participants?
                            .Where(p => p.Type != ParticipantType.Sender && message.Participants.Any(np => np.PersonId == p.PersonId))
                            .Foreach(p => p.StatusId = (int)MessageStatus.Read);

                    if (message.Participants.All(p => p.StatusId == (int)MessageStatus.Read))
                        CurrentEntity.StatusId = (int)MessageStatus.Read;
                    break;
                case MessageEvent.Update:
                    CurrentEntity.StatusId = (int)MessageStatus.Draft;
                    CurrentEntity.Senders?.Foreach(p => p.StatusId = (int)MessageStatus.Draft);
                    break;
                case MessageEvent.Delete:
                    CurrentEntity.Senders?.Foreach(p => p.StatusId = (int)MessageStatus.Deleted);
                    if (message.Participants == null)
                        CurrentEntity.Participants?.Where(p => p.Type != ParticipantType.Sender).Foreach(p => p.StatusId = (int)MessageStatus.Deleted);
                    else
                        CurrentEntity.Participants?
                            .Where(p => p.Type != ParticipantType.Sender && message.Participants.Any(np => np.PersonId == p.PersonId))
                            .Foreach(p => p.StatusId = (int)MessageStatus.Deleted);

                    if (message.Participants.All(p => p.StatusId == (int)MessageStatus.Deleted))
                        CurrentEntity.StatusId = (int)MessageStatus.Deleted;
                    break;
                case MessageEvent.Fail:
                    CurrentEntity.StatusId = (int)MessageStatus.Failed;
                    CurrentEntity.Participants?.Foreach(p => p.StatusId = (int)MessageStatus.Failed);
                    break;

                default:
                    break;
            }
        }
        public virtual  async Task UpdateStatus(MessageEvent messageEventCode, TMessage message, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (message.MessageId > 0)
                await LoadEntityAsync(message.MessageId);
            else
            {
                await CurrentRepository.InsertAsync(message, cancellationToken);
                CurrentEntity = message;
            }

            UpdateStatusInternal(messageEventCode, message);
            await RepositoryProvider.SaveChangesAsync(cancellationToken: cancellationToken);
        }

        public async Task<bool> Exists(MessageType type, long id, CancellationToken cancellationToken)
        {

            return await Task.Run(() => CurrentRepository.GetQueryable().Any(m => m.MessageId == id && m.Type == type));

        }

        public virtual Task<object> GetStatistics(MessageType type, int? instanceId = null, CancellationToken cancellationToken = default)
        {
            return Task.Run<object>(() => {
                var statGroup = CurrentRepository.GetQueryable(m => m,
                    m => m.Type == type && (!instanceId.HasValue || !m.InstanceId.HasValue || m.InstanceId == instanceId),
                    includeProperties: new string[] { "Status" },
                    flags: Core.Data.Enums.QueryFlags.DisableTracking)
                    .GroupBy(m => m.StatusId).ToList();
                return new
                {
                    Statuses = statGroup.Select(mg => new
                    {
                        Status = new { Id = mg.Key, Display = mg.First()?.Status?.Name },
                        Count = mg.Count()
                    } as object).ToList()
                };
            }, cancellationToken);
        }
    }
}
