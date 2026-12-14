using System;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Text.SmartSmsGateway
{
    public class SmartSmsGatewayMessagingClient : BaseTextMessagingClient
    {
        private readonly SmartSmsGatewayConfiguration _options;
        private readonly Func<HttpClient> _httpClientFactory;

        public SmartSmsGatewayMessagingClient(IOptions<SmartSmsGatewayConfiguration> options,
            ILogger<SmartSmsGatewayMessagingClient> logger,
            IMessageService<TextMessage> messageService = null)
            : this(options, logger, messageService, () => new HttpClient())
        {
        }

        /// <summary>Test seam (InternalsVisibleTo): supplies the HTTP transport.</summary>
        internal SmartSmsGatewayMessagingClient(IOptions<SmartSmsGatewayConfiguration> options,
            ILogger<SmartSmsGatewayMessagingClient> logger, IMessageService<TextMessage> messageService,
            Func<HttpClient> httpClientFactory) : base(logger, messageService)
        {
            _options = options.Value;
            _httpClientFactory = httpClientFactory;
        }

        public override async Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
            ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>> files = null,
            string from = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(from)) from = _options.SenderId;

            var client = _httpClientFactory();

            dynamic message = new JObject();

            switch (contentType)
            {
                case ContentType.Text:
                    message.text = body;
                    message.unicode = 0;
                    break;
                case ContentType.Json:
                    message = JObject.Parse(body);
                    break;
                default:
                    throw new MessageException($"{contentType.ToString()} is not supported to send via text message",
                        code: "MESSAGING_TEXT_SSG_NOT_SUPPORTED_TYPE");
            }


            var messageIds = new List<string>();

            message.receiver = new JArray(recipients.ToArray());
            message.sender = from; // the `from` argument, with the configured SenderId as the fallback (set at the top of the method)

            var jRequest = JObject.FromObject(new
            {
                data = new
                {
                    username = _options.Username,
                    password = _options.Password,
                    messages = new JArray(message)
                }
            });
            var requestContentType = new StringContent(jRequest.ToString(), Encoding.UTF8, "application/json");
            var response = await client.PostAsync(_options.RequestUrl, requestContentType, cancellationToken);
            response.EnsureSuccessStatusCode();
            var strResponseMessage = await response.Content.ReadAsStringAsync();
            var responseMessage = string.IsNullOrEmpty(strResponseMessage)
                ? new JObject()
                : JObject.Parse(strResponseMessage);
            var responsesTokens = responseMessage.SelectTokens("$.data.responses");
            var errorMessageBuilder = new StringBuilder();
            var okAnswers = 0;
            var failedAnswers = 0;
            foreach (var responsesToken in responsesTokens)
            {
                // Every answer is read (one per recipient), so a mixed result is counted as it is.
                // "responses": null is "no answers" (R100); anything but an array (an object, a scalar) is a malformed reply.
                if (responsesToken is not JArray)
                {
                    if (responsesToken.Type == JTokenType.Null) continue;
                    throw new MessageException("SmartSmsGateway returned a responses value that is not an array", code: "MESSAGING_TEXT_SSG_SEND_ERROR");
                }

                foreach (var answer in responsesToken.Children())
                {
                    // F1 / M1: an entry that is not an object counts as a failed answer, so the partial-success rule decides: an earlier delivered recipient is not discarded.
                    if (answer is not JObject)
                    {
                        failedAnswers++;
                        errorMessageBuilder.Append("malformed answer");
                        continue;
                    }

                    var id = answer["messageid"]?.ToString();
                    if (id != null) messageIds.Add(id);
                    if (answer["status"]?.ToString() != "OK")
                    {
                        failedAnswers++;
                        errorMessageBuilder.Append(answer["error"]?.ToString());
                    }
                    else
                    {
                        okAnswers++;
                    }
                }
            }

            var responseStatus = responseMessage.SelectToken("$.data.status")?.Value<string>();
            if (responseStatus is "OK" or "SUCCESS")
            {
                // The top-level status says the gateway accepted the request, not that a number was reached: when every per-recipient answer failed, nothing was sent.
                if (failedAnswers > 0 && okAnswers == 0)
                {
                    throw new MessageException(errorMessageBuilder.Length > 0 ? errorMessageBuilder.ToString() : "The gateway rejected every recipient",
                        code: "MESSAGING_TEXT_SSG_SEND_ERROR");
                }

                return new MessageResult()
                {
                    IdentifierToken = messageIds.ToArray(),
                    Succeeded = true,
                    Properties = new Dictionary<string, object>()
                    {
                        {"status", responseStatus},
                        // A partial success (some recipients failed) is a success; the failures are counted like the Twilio sender does.
                        {"failed", failedAnswers},
                        {"error", new MessageException(errorMessageBuilder.ToString()).Detail} // the gateway text: redacted and capped, never raw
                    }
                };
            }

            if (errorMessageBuilder.Length > 0)
            {
                throw new MessageException(errorMessageBuilder.ToString(),
                    code: "MESSAGING_TEXT_SSG_SEND_ERROR");
            }


            throw new MessageException(responseMessage.SelectToken("$.data.error")?.Value<string>(),
                "MESSAGING_TEXT_SSG_SEND_ERROR");

        }
    }
}