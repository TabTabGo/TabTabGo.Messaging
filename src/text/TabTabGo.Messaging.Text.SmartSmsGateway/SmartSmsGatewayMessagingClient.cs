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
            IMessageService<TextMessage>? messageService)
            : this(options, logger, messageService, () => new HttpClient())
        {
        }

        public SmartSmsGatewayMessagingClient(IOptions<SmartSmsGatewayConfiguration> options,
            ILogger<SmartSmsGatewayMessagingClient> logger, IMessageService<TextMessage>? messageService = null,
            IHttpClientFactory? httpClientFactory = null)
            : this(options, logger, messageService, () => new HttpClient())
        {
        }

        /// <summary>Test seam (InternalsVisibleTo): supplies the HTTP transport.</summary>
        internal SmartSmsGatewayMessagingClient(IOptions<SmartSmsGatewayConfiguration> options,
            ILogger<SmartSmsGatewayMessagingClient> logger, IMessageService<TextMessage>? messageService,
            Func<HttpClient> httpClientFactory) : base(logger, messageService)
        {
            _options = options.Value;
            _httpClientFactory = httpClientFactory;
        }

        public override async Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
            ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null,
            string? from = null, CancellationToken cancellationToken = default)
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
            message.sender = _options.SenderId;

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
            foreach (var responsesToken in responsesTokens)
            {
                if (responsesToken.First == null) continue;
                messageIds.Add(responsesToken.First["messageid"]?.ToString()!);
                if (responsesToken.First["status"]?.ToString() != "OK")
                {
                    errorMessageBuilder.Append(responsesToken.First["error"]?.ToString());
                }
            }

            var responseStatus = responseMessage.SelectToken("$.data.status")?.Value<string>();
            if (responseStatus is "OK" or "SUCCESS")
                return new MessageResult()
                {
                    IdentifierToken = messageIds.ToArray(),
                    Succeeded = true,
                    Properties = new Dictionary<string, object>()
                    {
                        {"status", responseStatus},
                        {"error", errorMessageBuilder.ToString()}
                    }
                };
            if (errorMessageBuilder.Length > 0)
            {
                throw new MessageException(errorMessageBuilder.ToString(),
                    code: "MESSAGING_TEXT_SSG_SEND_ERROR");
            }


            throw new MessageException(responseMessage.SelectToken("$.data.error")?.Value<string>() ?? string.Empty,
                "MESSAGING_TEXT_SSG_SEND_ERROR");

        }
    }
}