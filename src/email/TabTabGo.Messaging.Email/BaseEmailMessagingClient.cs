using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;


namespace TabTabGo.Messaging.Email
{
    public abstract class BaseEmailMessagingClient : IEmailMessagingClient
    {
        protected readonly IMessageService<EmailMessage>? _messageService;
        protected readonly ILogger<BaseEmailMessagingClient> _logger;
        protected EmailConfiguration _configuration;

        public BaseEmailMessagingClient(ILogger<BaseEmailMessagingClient> logger, IOptions<EmailConfiguration> options,
            IMessageService<EmailMessage> messageService = null)
        {
            _messageService = messageService;
            _logger = logger;
            _configuration = options.Value;
        }

        public abstract Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
            IEnumerable<MailAddress> cc, IEnumerable<MailAddress> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, MessagePriority messagePriority = MessagePriority.Normal,
            CancellationToken cancellationToken = default(CancellationToken));

        public virtual Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string> cc,
            IEnumerable<string> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, CancellationToken cancellationToken = default(CancellationToken))
        {
            // MSG-12: cc and bcc are optional; null means none.
            return SendEmail(new MailAddress(from), to.Select(t => new MailAddress(t)),
                (cc ?? Enumerable.Empty<string>()).Select(t => new MailAddress(t)),
                (bcc ?? Enumerable.Empty<string>()).Select(t => new MailAddress(t)), subject, body, isBodyHtml,
                files, MessagePriority.Normal, cancellationToken);
        }

        public virtual Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, string subject,
            string body, bool isBodyHtml, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendEmail(from, to, null, null, subject, body, isBodyHtml, null,MessagePriority.Normal, cancellationToken);
        }

        public virtual Task<MessageResult> SendEmail(IEnumerable<MailAddress> to, IEnumerable<MailAddress> cc,
            IEnumerable<MailAddress> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, MessagePriority messagePriority = MessagePriority.Normal,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendEmail(new MailAddress(_configuration.FromEmail, _configuration.FromEmailDisplay), to, cc, bcc,
                subject, body, isBodyHtml, files, messagePriority, cancellationToken);
        }

        public virtual Task<MessageResult> SendEmail(IEnumerable<MailAddress> to, string subject, string body,
            bool isBodyHtml, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendEmail(new MailAddress(_configuration.FromEmail, _configuration.FromEmailDisplay), to, subject,
                body, isBodyHtml, cancellationToken);
        }

        public virtual Task<MessageResult> SendEmail(IEnumerable<string> to, IEnumerable<string> cc,
            IEnumerable<string> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, CancellationToken cancellationToken = default(CancellationToken))
        {
            return SendEmail(_configuration.FromEmail, to, cc, bcc, subject, body, isBodyHtml, files, cancellationToken);
        }

        public virtual async Task<bool> SendMessage(EmailMessage message,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var from = message.Senders.FirstOrDefault();
            if (_messageService != null)
            {
                await _messageService.UpdateStatus(MessageEvent.Draft, message, cancellationToken);
            }

            try
            {
                var result = await SendEmail(new MailAddress(from.Email, from.DisplayName)
                    , message.Recipients.Select(p => new MailAddress(p.Email, p.DisplayName))
                    , message.Participants.Where(p => p.Type == ParticipantType.CarbonCopy)
                        .Select(p => new MailAddress(p.Email, p.DisplayName))
                    , message.Participants.Where(p => p.Type == ParticipantType.BlindCarbonCopy)
                        .Select(p => new MailAddress(p.Email, p.DisplayName))
                    , message.Subject
                    , message.Body
                    , message.ContentType == ContentType.Html
                    , null //TODO files
                );

                if (result.Succeeded)
                {
                    if (result.IdentifierToken != null)
                        message.Properties["IdentifierToken"] = result.IdentifierToken;
                    if(_messageService != null)
                        await _messageService.UpdateStatus(MessageEvent.Sent, message, cancellationToken);
                }
                else
                {
                    // MSG-11: a failed send is never reported as success, with or without a message service.
                    if (_messageService != null)
                    {
                        await _messageService.UpdateStatus(MessageEvent.Fail, message as EmailMessage, cancellationToken);
                    }

                    // The code stays SEND_MESSAGE_EMAIL_FAILED as in 8.0.0 (the rename to MESSAGING_EMAIL_SEND_FAILED is v10).
                    var providerError = result?.Exception;
                    throw new MessageException((providerError as MessageException)?.Detail ?? providerError?.Message ?? "Failed to send message",
                        MessageException.Sanitize(providerError), "SEND_MESSAGE_EMAIL_FAILED");
                }

                return true;
            }
            catch (Exception ex)
            {
                if (_messageService != null)
                {
                    await _messageService.UpdateStatus(MessageEvent.Fail, message as EmailMessage, cancellationToken);
                }

                throw ex;
            }
        }

        public async Task<bool> UpdateMessage(Guid messageId, EmailMessage message, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public virtual Task<bool> Broadcast(EmailMessage message, bool saveMessage = true,
            CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }
    }
}