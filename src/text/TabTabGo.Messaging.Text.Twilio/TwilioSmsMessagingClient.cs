using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using Twilio;
using Twilio.Clients;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Types;

namespace TabTabGo.Messaging.Text.Twilio
{
    public class TwilioSmsMessagingClient : BaseTextMessagingClient
    {
        private readonly TwilioConfiguration _options;
        private readonly ITwilioRestClient? _restClient;

        public TwilioSmsMessagingClient(IOptions<TwilioConfiguration> options, ILogger<TwilioSmsMessagingClient> logger,
            IMessageService<TextMessage>? messageService = null) : base(logger, messageService)
        {
            _options = options.Value;
        }

        internal TwilioSmsMessagingClient(IOptions<TwilioConfiguration> options, ILogger<TwilioSmsMessagingClient> logger,
        IMessageService<TextMessage>? messageService, Func<TwilioConfiguration, ITwilioRestClient> restClientFactory) : this(options, logger, messageService)
    {
    }

    /// <summary>Test seam (InternalsVisibleTo): a fake REST client replaces the process-global Twilio client.</summary>
        internal TwilioSmsMessagingClient(IOptions<TwilioConfiguration> options, ILogger<TwilioSmsMessagingClient> logger,
            IMessageService<TextMessage>? messageService, ITwilioRestClient restClient) : this(options, logger, messageService)
        {
            _restClient = restClient;
        }

        public override async Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
            ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null,
            string? from = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(from)) from = _options.SenderId;

            //var twilioClient = new TwilioRestClient();
            if (_restClient == null) TwilioClient.Init(_options.AccountsId, _options.AuthToken);
            var messageIds = new List<string>();
            var messageTasks = new List<Task<MessageResource>>();
            var messageOptions = recipients.Select(r => new CreateMessageOptions(new PhoneNumber(r)));

            foreach (var messageOption in messageOptions)
            {
                //TODO find better way
                if (string.IsNullOrEmpty(_options.MessagingServiceSid))
                {
                    messageOption.From = new PhoneNumber(from);
                }
                else
                {
                    messageOption.MessagingServiceSid = _options.MessagingServiceSid;
                }

                messageOption.Body = body;


                messageTasks.Add(MessageResource.CreateAsync(messageOption, _restClient));
            }

            Task.WaitAll(messageTasks.ToArray());

            var messageResources = messageTasks.Select(mt => mt.Result);
            var errorMessageBuilder = new StringBuilder();
            string? firstErrorCode = null; // the provider's code travels in MessageException.Code (the detail text is redacted)
            foreach (var messageResource in messageResources)
            {
                if (messageResource.Status == MessageResource.StatusEnum.Failed)
                {
                    var errorMessage =
                        $"Twilio SMS failed: Sid={messageResource.Sid}, ErrorCode={messageResource.ErrorCode}, Message={messageResource.ErrorMessage}"; // no body, no number
                    errorMessageBuilder.Append(errorMessage + Environment.NewLine);
                firstErrorCode ??= "TWILIO_" + messageResource.ErrorCode;
                    // No body and no number in logs (they are often OTPs / personal data): sid, error code and count only.
                    _logger.LogError("Twilio SMS send failed: Sid={Sid}, ErrorCode={ErrorCode}, Recipients={RecipientCount}",
                        messageResource.Sid, messageResource.ErrorCode, messageTasks.Count);
                }
                else
                {
                    messageIds.Add(messageResource.Sid);
                }
            }

            if (errorMessageBuilder.Length > 0) throw new MessageException(errorMessageBuilder.ToString(), firstErrorCode);
            return new MessageResult()
            {
                IdentifierToken = messageIds.ToArray(),
                Succeeded = true,
            };
        }
    }
}