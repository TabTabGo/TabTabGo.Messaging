using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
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
        /// <summary>Name of the <see cref="HttpClient"/> requested from <see cref="IHttpClientFactory"/>.</summary>
        public const string HttpClientName = "TabTabGo.Messaging.SendGrid";

        // Used when no IHttpClientFactory is registered: one client for the process instead of one per email (MSG-27).
        // PooledConnectionLifetime lets the shared client follow DNS changes.
        private static readonly HttpClient SharedHttpClient =
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

        private new readonly SendGridConfiguration _configuration;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly HttpClient _fallbackClient;

        /// <summary>
        /// The 8.0.0 constructor: callers compiled against 8.0.0 keep binding (the metadata signature is unchanged). The
        /// message service is required in source so that a two-argument call binds to the four-argument constructor
        /// instead of being ambiguous (CS0121).
        /// </summary>
        public SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage> messageService)
            : this(logger, options, messageService, null, SharedHttpClient)
        {
        }

        /// <summary>
        /// Chosen by Microsoft DI whenever it can resolve it (it has the most parameters): the factory and the message
        /// service are each optional, so a factory alone, a message service alone, both or neither all work. A
        /// two-argument call binds here; a three-argument call binds to the constructor above.
        /// </summary>
        public SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage> messageService = null, IHttpClientFactory httpClientFactory = null)
            : this(logger, options, messageService, httpClientFactory, SharedHttpClient)
        {
        }

        /// <summary>Test seam (InternalsVisibleTo): the client used when no factory is registered.</summary>
        internal SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage> messageService, HttpClient fallbackClient)
            : this(logger, options, messageService, null, fallbackClient)
        {
        }

        private SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage> messageService, IHttpClientFactory httpClientFactory, HttpClient fallbackClient)
            : base(logger, options, messageService)
        {
            _configuration = options.Value;
            _httpClientFactory = httpClientFactory;
            _fallbackClient = fallbackClient;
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
            var clientOptions = new SendGridClientOptions { ApiKey = _configuration.ApiKey, UrlPath = _configuration.UrlPath };
            if (!string.IsNullOrEmpty(_configuration.Server)) clientOptions.Host = _configuration.Server;
            if (!string.IsNullOrEmpty(_configuration.Version)) clientOptions.Version = _configuration.Version;
            var sendGridClient = new SendGridClient(
                _httpClientFactory?.CreateClient(HttpClientName) ?? _fallbackClient, clientOptions);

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