using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SendGrid;
using System.Threading;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SendGrid.Helpers.Mail;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Email.SendGrid
{
    /// <summary>Sends email through the SendGrid v3 API over the named <see cref="HttpClient"/> <see cref="HttpClientName"/>; failures are failed results with a sanitised <see cref="Exceptions.MessageException"/>.</summary>
    public class SendGridEmailMessagingClient : BaseEmailMessagingClient
    {
        /// <summary>Name of the <see cref="HttpClient"/> requested from <see cref="IHttpClientFactory"/>.</summary>
        public const string HttpClientName = "TabTabGo.Messaging.SendGrid";

        // Used when no IHttpClientFactory is registered: one client for the process instead of one per email (MSG-27).
        // PooledConnectionLifetime lets the shared client follow DNS changes.
        private static readonly HttpClient SharedHttpClient =
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

        private new readonly SendGridConfiguration _configuration;
        private readonly IHttpClientFactory? _httpClientFactory;
        private readonly HttpClient _fallbackClient;

        /// <summary>
        /// The 8.0.0 constructor: callers compiled against 8.0.0 keep binding (the metadata signature is unchanged). The
        /// message service is required in source so that a two-argument call binds to the four-argument constructor
        /// instead of being ambiguous (CS0121).
        /// </summary>
        public SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage>? messageService)
            : this(logger, options, messageService, null, SharedHttpClient)
        {
        }

        /// <summary>
        /// Chosen by Microsoft DI whenever it can resolve it (it has the most parameters): the factory and the message
        /// service are each optional, so a factory alone, a message service alone, both or neither all work. A
        /// two-argument call binds here; a three-argument call binds to the constructor above.
        /// </summary>
        public SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage>? messageService = null, IHttpClientFactory? httpClientFactory = null)
            : this(logger, options, messageService, httpClientFactory, SharedHttpClient)
        {
        }

        /// <summary>Test seam (InternalsVisibleTo): the client used when no factory is registered.</summary>
        internal SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage>? messageService, HttpClient fallbackClient)
            : this(logger, options, messageService, null, fallbackClient)
        {
        }

        private SendGridEmailMessagingClient(ILogger<SendGridEmailMessagingClient> logger, IOptions<SendGridConfiguration> options,
            IMessageService<EmailMessage>? messageService, IHttpClientFactory? httpClientFactory, HttpClient fallbackClient)
            : base(logger, options, messageService)
        {
            _configuration = options.Value;
            _httpClientFactory = httpClientFactory;
            _fallbackClient = fallbackClient;
        }

        /// <inheritdoc />
        public override Task<MessageResult> SendEmail(string from, IEnumerable<string> to, IEnumerable<string>? cc,
            IEnumerable<string>? bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>>? files, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(to);
            return SendEmail(
                new MailAddress(from)
                , to.Select(a => new MailAddress(a))
                , cc?.Select(a => new MailAddress(a))
                , bcc?.Select(a => new MailAddress(a))
                , subject
                , body
                , isBodyHtml
                , files
                , MessagePriority.Normal
                , cancellationToken);
        }

        /// <inheritdoc />
        public override async Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
            IEnumerable<MailAddress>? cc, IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>>? files, MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(to);
            var recipients = to.ToList();
            if (recipients.Count == 0)
            {
                throw new ArgumentException("At least one recipient is required.", nameof(to));
            }

            var clientOptions = new SendGridClientOptions { ApiKey = _configuration.ApiKey, UrlPath = _configuration.UrlPath };
            if (!string.IsNullOrEmpty(_configuration.Server)) clientOptions.Host = _configuration.Server;
            if (!string.IsNullOrEmpty(_configuration.Version)) clientOptions.Version = _configuration.Version;
            var sendGridClient = new SendGridClient(
                _httpClientFactory?.CreateClient(HttpClientName) ?? _fallbackClient, clientOptions);

            var msg = new SendGridMessage()
            {
                From = new EmailAddress(from.Address, from.DisplayName),
                Subject = subject,
                TrackingSettings = new TrackingSettings()
                {
                    ClickTracking = new ClickTracking() {Enable = false},
                    SubscriptionTracking = new SubscriptionTracking() {Enable = false},
                    OpenTracking = new OpenTracking() {Enable = false}
                }
            };

            foreach (var toAddress in recipients)
            {
                msg.AddTo(toAddress.Address, toAddress.DisplayName);
            }

            foreach (var address in cc ?? Enumerable.Empty<MailAddress>())
            {
                msg.AddCc(address.Address, address.DisplayName);
            }

            foreach (var address in bcc ?? Enumerable.Empty<MailAddress>())
            {
                msg.AddBcc(address.Address, address.DisplayName);
            }

            if (isBodyHtml)
            {
                msg.HtmlContent = body;
            }
            else
            {
                msg.PlainTextContent = body;
            }

            // MSG-28: each attachment is awaited (no blocking wait) and read from the start of a seekable stream.
            foreach (var file in files ?? new List<KeyValuePair<string, Stream>>())
            {
                if (file.Value.CanSeek)
                {
                    file.Value.Position = 0;
                }

                await msg.AddAttachmentAsync(file.Key, file.Value, cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            // MSG-30: priority is sent as the two headers mail clients read.
            switch (messagePriority)
            {
                case MessagePriority.High:
                    msg.AddHeader("X-Priority", "1");
                    msg.AddHeader("Importance", "high");
                    break;
                case MessagePriority.Low:
                    msg.AddHeader("X-Priority", "5");
                    msg.AddHeader("Importance", "low");
                    break;
            }

            // See https://sendgrid.com/docs/User_Guide/Settings/tracking.html
            msg.SetClickTracking(_configuration.EnableClickTracking, _configuration.EnableTextClickTracking);

            // EmailConfiguration.Timeout bounds the whole call (send and read of the answer); the caller's token still wins.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (_configuration.Timeout > TimeSpan.Zero && _configuration.Timeout != System.Threading.Timeout.InfiniteTimeSpan)
            {
                timeout.CancelAfter(_configuration.Timeout);
            }

            try
            {
                var response = await sendGridClient.SendEmailAsync(msg, timeout.Token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.Accepted)
                {
                    return new MessageResult {Exception = null, Succeeded = true};
                }

                var data = await response.Body.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                // An empty body (a gateway error, a 401 from a proxy) would leave no detail at all: the status code is always there.
                var detail = string.IsNullOrWhiteSpace(data) ? $"SendGrid answered HTTP {(int)response.StatusCode} with no body" : data;
                return Failed(new MessageException(detail, MessagingErrorCodes.EmailSendFailed));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
            {
                // Type name only: the exception text can carry the request URL and server replies.
                _logger.LogError("SendGrid send failed: {ExceptionType}", ex.GetType().Name);
                return Failed(new MessageException("SendGrid transport failed", ex, MessagingErrorCodes.EmailSendFailed));
            }
        }

        private static MessageResult Failed(MessageException error) => new()
        {
            Succeeded = false,
            ErrorCode = MessagingErrorCodes.EmailSendFailed,
            ErrorMessage = "The email could not be sent.",
            Exception = error,
        };

        /// <inheritdoc />
        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, string subject,
            string body, bool isBodyHtml, CancellationToken cancellationToken = default)
        {
            return SendEmail(from, to, null, null, subject, body, isBodyHtml, null, MessagePriority.Normal, cancellationToken);
        }
    }
}
