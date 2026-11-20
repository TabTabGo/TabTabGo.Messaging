using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Microsoft.Extensions.Logging;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Notification
{
    public class NotificationManager : INotificationMessaging
    {
        private readonly IEnumerable<INotificationProvider> _notificationProviders;
        private readonly IMessageService<NotificationMessage>? _messageService;
        private ILogger<NotificationManager> _logger;
        public NotificationManager(
            ILogger<NotificationManager> logger,
            IEnumerable<INotificationProvider> notificationProviders,
            IMessageService<NotificationMessage>? messageService = null)
        {
            _notificationProviders = notificationProviders;
            _logger = logger;
            _messageService = messageService;
        }
   
        [Obsolete("Broadcast(string, string, ...) has no recipients, so it always throws MESSAGING_NO_RECIPIENTS. Use Notify(...) with recipients or Broadcast(NotificationMessage, ...).")]
        public Task<bool> Broadcast(string body, string title, MessagePriority messagePriority = MessagePriority.Normal,
            IDictionary<string, object>? data = null, CancellationToken cancellationToken = default)
        {
            return this.SendMessage(new NotificationMessage
            {
                Body = body,
                Priority = messagePriority,
                ExtraProperties = ToExtra(data)
            }, false, cancellationToken);
        }
        
        public virtual Task<bool> Broadcast(NotificationMessage message, bool saveMessage = true, CancellationToken cancellationToken = default)
        {
            return this.SendMessage(message, saveMessage, cancellationToken);
        }

        public Task<bool> Notify(MobileParticipant toUser, string body, string title, 
            MessagePriority messagePriority = MessagePriority.Normal, IDictionary<string, object>? data = null,
            bool save = true, string? referenceType = null, string? referenceNo = null, CancellationToken cancellationToken = default)
        {
            return this.SendMessage(new NotificationMessage
            {
                Subject = title,
                Body = body,
                Priority = messagePriority,
                ExtraProperties = ToExtra(data),
                ReferenceNo = referenceNo,
                ReferenceType = referenceType,
                Participants = new List<Participant>() { toUser }
            }, save,
                cancellationToken);
        }

        public Task<bool> Notify(IEnumerable<MobileParticipant> toUsers, string body, string title, 
            MessagePriority messagePriority = MessagePriority.Normal, IDictionary<string, object>? data = null, 
            bool save = true, string? referenceType = null, string? referenceNo = null, CancellationToken cancellationToken = default)
        {
            return this.SendMessage(new NotificationMessage
            {
                Body = body,
                Priority = messagePriority,
                ExtraProperties = ToExtra(data),
                ReferenceNo = referenceNo,
                ReferenceType = referenceType,
                Participants = toUsers.Cast<Participant>().ToList()
            },
            save,
            cancellationToken);
        }
        private static IDictionary<string, object?> ToExtra(IDictionary<string, object>? data) =>
            data == null ? new Dictionary<string, object?>() : data.ToDictionary(i => i.Key, i => (object?)i.Value);

        public virtual Task<bool> SendMessage(NotificationMessage message, CancellationToken cancellationToken = default)
        {
            return SendMessage(message, true, cancellationToken);
        }

        public async Task<bool> UpdateMessage(Guid messageId, NotificationMessage message, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }
        

        private async Task<bool> SendMessage(NotificationMessage message, bool saveMessage, CancellationToken cancellationToken = default)
        {
            var userDevices = message.Participants!.Where(p => p.Type == ParticipantType.Recipient)?.Cast<MobileParticipant>().ToList();
            if (userDevices == null || !userDevices.Any())
            {
                throw new MessageException("No notification recipients", "MESSAGING_NO_RECIPIENTS");
            }

            if (_notificationProviders == null || !_notificationProviders.Any())
            {
                throw new MessageException("No notification providers found", "NOTIFICATION_PROVIDERS_NOT_FOUND");
            }
            
            var usersPerProvider = userDevices.GroupBy(ud => ud.NotificationProvider);
            var notificationResults = new List<KeyValuePair<MobileParticipant,MessageResult>>();
            foreach (var item in usersPerProvider)
            {
                var service = _notificationProviders.FirstOrDefault(ps => ps.Provider.Equals(item.Key, StringComparison.CurrentCultureIgnoreCase));
                if (service != null)
                {
                    notificationResults.AddRange(await service.PushNotification(item.ToArray(), message, cancellationToken));
                    
                }
            }

            // MSG-55: failures are counted whether or not the message is saved.
            int countFailed = notificationResults.Count(r => !r.Value.Succeeded);
            if (saveMessage)
            {
                if (_messageService != null)
                {
                    await _messageService.UpdateStatus(MessageEvent.Sent, message, cancellationToken);
                }
                
                foreach (var messageResult in notificationResults)
                {
                    var user = userDevices.FirstOrDefault(u => u.Token == messageResult.Key.Token);
                    user!.ExtraProperties["NotificationResult"] = messageResult.Value;
                }
                
                if (countFailed == notificationResults.Count && _messageService != null)
                {
                    await _messageService.UpdateStatus(MessageEvent.Fail, message, cancellationToken);
                }
                // await _messageService.Create(message, cancellationToken);

            }

            if (notificationResults.Count == 0)
            {
                throw new MessageException("No notification providers found", "NOTIFICATION_FAILED");
                
            }
            if (countFailed == notificationResults.Count)
            {
                var providerError = notificationResults.First().Value?.Exception;
                throw new MessageException((providerError as MessageException)?.Detail ?? providerError?.Message ?? $"Notification failed for {countFailed} devices",
                    MessageException.Sanitize(providerError), "NOTIFICATION_FAILED");
            }
            // Error handler
            return true;
        }


    }



}
