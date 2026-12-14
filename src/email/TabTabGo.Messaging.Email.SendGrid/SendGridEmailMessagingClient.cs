using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Mail;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SendGrid;
using TabTabGo.Messaging.Exceptions;
using System.Threading;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SendGrid.Helpers.Mail;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Email.SendGrid
{
    public class SendGridEmailMessagingClient : BaseEmailMessagingClient
    {
        private new readonly SendGridConfiguration _configuration;

        public SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage> messageService = null) : base(logger, options, messageService)
        {
            _configuration = options.Value;
        }

        public override Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string> cc,
            IEnumerable<string> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, CancellationToken cancellationToken = default)
        {
            return SendEmail(
                new MailAddress(from)
                , to?.Select(a => new MailAddress(a))
                , cc?.Select(a => new MailAddress(a))
                , bcc?.Select(a => new MailAddress(a))
                , subject
                , body
                , isBodyHtml
                , files
                , MessagePriority.Normal
                , cancellationToken);
        }

        public override async Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
            IEnumerable<MailAddress> cc, IEnumerable<MailAddress> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default)
        {
            //var credentials = new NetworkCredential(username, pswd);
            var sendGridClient = new SendGridClient(_configuration.ApiKey, _configuration.Server,
                version: _configuration.Version, urlPath: _configuration.UrlPath);

            var msg = new SendGridMessage()
            {
                From = new EmailAddress(from.Address, from.DisplayName),
                Subject = subject,
                //TODO add to configure 
                TrackingSettings = new TrackingSettings()
                {
                    ClickTracking = new ClickTracking() {Enable = false},
                    SubscriptionTracking = new SubscriptionTracking() {Enable = false},
                    OpenTracking = new OpenTracking() {Enable = false}
                }
            };

            foreach (var toAddress in to)
            {
                msg.AddTo(toAddress.Address, toAddress.DisplayName);
            }

            if (cc != null && cc.Any())
            {
                foreach (var address in cc)
                {
                    msg.AddCc(address.Address, address.DisplayName);
                }
            }

            if (bcc != null && bcc.Any())
            {
                foreach (var address in bcc)
                {
                    msg.AddBcc(address.Address, address.DisplayName);
                }
            }

            if (isBodyHtml)
            {
                msg.HtmlContent = body;
            }
            else
            {
                msg.PlainTextContent = body;
            }

            if (files != null && files.Any())
            {
                var attachTask = new List<Task>();
                foreach (var file in files)
                {
                    attachTask.Add(msg.AddAttachmentAsync(file.Key, file.Value));
                }

                Task.WaitAll(attachTask.ToArray());
            }

            // Disable click tracking.
            // See https://sendgrid.com/docs/User_Guide/Settings/tracking.html
            msg.SetClickTracking(_configuration.EnableClickTracking, _configuration.EnableTextClickTracking);

            var response = await sendGridClient.SendEmailAsync(msg);
            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                return new MessageResult {Exception = null, Succeeded = true};
            }
            else
            {
                var data = await response.Body.ReadAsStringAsync();
                return new MessageResult {Exception = new MessageException(data, "SEND_MESSAGE_EMAIL_FAILED"), Succeeded = false}; // redacted: the provider body can carry addresses
            }
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, string subject,
            string body, bool isBodyHtml, CancellationToken cancellationToken = default)
        {
            return SendEmail(from
                , to
                , null
                , null
                , subject
                , body
                , isBodyHtml
                , null
            );
        }
    }
}