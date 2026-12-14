using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.Text.SmartSmsGateway;

/// <summary>
/// SmartSmsGateway over HTTP. The request goes through the named <see cref="HttpClient"/>
/// <see cref="HttpClientName"/> from <see cref="IHttpClientFactory"/> when one is registered, otherwise through one shared
/// client for the process. Every answer of the gateway is read (one message id per recipient); the <c>from</c> argument is the
/// sender when given.
/// </summary>
public class SmartSmsGatewayMessagingClient : BaseTextMessagingClient
{
    /// <summary>Name of the <see cref="HttpClient"/> requested from <see cref="IHttpClientFactory"/>.</summary>
    public const string HttpClientName = "TabTabGo.Messaging.SmartSmsGateway";

    // Used when no IHttpClientFactory is registered: one client for the process, following DNS changes.
    private static readonly HttpClient SharedHttpClient = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

    private readonly SmartSmsGatewayConfiguration _options;
    private readonly Func<HttpClient> _httpClient;

    /// <summary>
    /// The 8.x constructor: callers compiled against it keep binding. The message service is required in source so that a
    /// two-argument call binds to the constructor below.
    /// </summary>
    public SmartSmsGatewayMessagingClient(IOptions<SmartSmsGatewayConfiguration> options,
        ILogger<SmartSmsGatewayMessagingClient> logger,
        IMessageService<TextMessage>? messageService)
        : this(options, logger, messageService, () => SharedHttpClient)
    {
    }

    /// <summary>Chosen by dependency injection when it can resolve it; the message service and the factory are each optional.</summary>
    public SmartSmsGatewayMessagingClient(IOptions<SmartSmsGatewayConfiguration> options,
        ILogger<SmartSmsGatewayMessagingClient> logger, IMessageService<TextMessage>? messageService = null,
        IHttpClientFactory? httpClientFactory = null)
        : this(options, logger, messageService, () => httpClientFactory?.CreateClient(HttpClientName) ?? SharedHttpClient)
    {
    }

    /// <summary>Test seam (InternalsVisibleTo): supplies the HTTP transport.</summary>
    internal SmartSmsGatewayMessagingClient(IOptions<SmartSmsGatewayConfiguration> options,
        ILogger<SmartSmsGatewayMessagingClient> logger, IMessageService<TextMessage>? messageService,
        Func<HttpClient> httpClientFactory) : base(logger, messageService)
    {
        _options = options.Value;
        _httpClient = httpClientFactory;
    }

    // GSM 03.38 basic alphabet and its extension table; any other character forces the unicode encoding.
    private const string GsmBasic = "@\u00a3$\u00a5\u00e8\u00e9\u00f9\u00ec\u00f2\u00c7\n\u00d8\u00f8\r\u00c5\u00e5\u0394_\u03a6\u0393\u039b\u03a9\u03a0\u03a8\u03a3\u0398\u039e\u00c6\u00e6\u00df\u00c9 !\"#\u00a4%&'()*+,-./0123456789:;<=>?\u00a1ABCDEFGHIJKLMNOPQRSTUVWXYZ\u00c4\u00d6\u00d1\u00dc\u00a7\u00bfabcdefghijklmnopqrstuvwxyz\u00e4\u00f6\u00f1\u00fc\u00e0";
    private const string GsmExtension = "\f^{}\\[~]|\u20ac";

    private static bool IsGsm(string? text) => text == null || text.All(c => GsmBasic.Contains(c) || GsmExtension.Contains(c));

    /// <inheritdoc />
    public override async Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
        ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null,
        string? from = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        if (string.IsNullOrEmpty(from)) from = _options.SenderId;

        JObject message;
        switch (contentType)
        {
            case ContentType.Text:
                // The gateway needs unicode=1 for any character outside the GSM 03.38 alphabet (Arabic, emoji, curly quotes).
                message = new JObject { ["text"] = body, ["unicode"] = IsGsm(body) ? 0 : 1 };
                break;
            case ContentType.Json:
                message = JObject.Parse(body);
                break;
            default:
                throw new MessageException($"{contentType} is not supported to send via text message",
                    code: "MESSAGING_TEXT_SSG_NOT_SUPPORTED_TYPE");
        }

        message["receiver"] = new JArray(recipients.ToArray());
        message["sender"] = from;

        var request = JObject.FromObject(new
        {
            data = new
            {
                username = _options.Username,
                password = _options.Password,
                messages = new JArray(message),
            },
        });

        string responseText;
        try
        {
            var client = _httpClient();
            using var content = new StringContent(request.ToString(), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(_options.RequestUrl, content, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // The status code is in the exception; the text can carry the URL or the number.
            throw new MessageException("SmartSmsGateway request failed", ex, MessagingErrorCodes.TextSendFailed);
        }

        var responseMessage = string.IsNullOrEmpty(responseText) ? new JObject() : JObject.Parse(responseText);
        var messageIds = new List<string>();
        var errors = new StringBuilder();
        var okAnswers = 0;
        var failedAnswers = 0;
        // MSG-52: every answer is read, not only the first.
        foreach (var answerList in responseMessage.SelectTokens("$.data.responses"))
        {
            // "responses": null is "no answers" (R100); anything but an array (an object, a scalar) is a malformed reply.
            if (answerList is not JArray)
            {
                if (answerList.Type == JTokenType.Null) continue;
                throw new MessageException("SmartSmsGateway returned a responses value that is not an array", code: "MESSAGING_TEXT_SSG_SEND_ERROR");
            }

            foreach (var answer in answerList.Children())
            {
                // F1 / M1: an entry that is not an object counts as a failed answer, so the partial-success rule decides: an earlier delivered recipient is not discarded.
                if (answer is not JObject)
                {
                    failedAnswers++;
                    errors.Append("malformed answer");
                    continue;
                }

                var id = answer["messageid"]?.ToString();
                if (id != null) messageIds.Add(id);
                if (answer["status"]?.ToString() != "OK")
                {
                    failedAnswers++;
                    errors.Append(answer["error"]?.ToString());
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
                throw new MessageException(errors.Length > 0 ? errors.ToString() : "The gateway rejected every recipient", code: "MESSAGING_TEXT_SSG_SEND_ERROR");
            }

            return new MessageResult
            {
                IdentifierToken = messageIds.ToArray(),
                Succeeded = true,
                Properties = new Dictionary<string, object>
                {
                    { "status", responseStatus },
                    // A partial success (some recipients failed) is a success; the failures are counted like the Twilio sender does.
                    { "failed", failedAnswers },
                    // The gateway's own error text: redacted and capped like every other provider text (never raw).
                    { "error", new MessageException(errors.ToString()).Detail },
                },
            };
        }

        if (errors.Length > 0)
        {
            throw new MessageException(errors.ToString(), code: "MESSAGING_TEXT_SSG_SEND_ERROR");
        }

        throw new MessageException(responseMessage.SelectToken("$.data.error")?.Value<string>() ?? string.Empty, "MESSAGING_TEXT_SSG_SEND_ERROR");
    }
}
