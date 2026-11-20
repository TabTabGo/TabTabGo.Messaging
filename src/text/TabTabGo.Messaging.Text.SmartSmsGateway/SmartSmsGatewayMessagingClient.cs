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
                message = new JObject { ["text"] = body, ["unicode"] = 0 };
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
        // MSG-52: every answer is read, not only the first.
        foreach (var answerList in responseMessage.SelectTokens("$.data.responses"))
        {
            foreach (var answer in answerList.Children())
            {
                var id = answer["messageid"]?.ToString();
                if (id != null) messageIds.Add(id);
                if (answer["status"]?.ToString() != "OK")
                {
                    errors.Append(answer["error"]?.ToString());
                }
            }
        }

        var responseStatus = responseMessage.SelectToken("$.data.status")?.Value<string>();
        if (responseStatus is "OK" or "SUCCESS")
        {
            return new MessageResult
            {
                IdentifierToken = messageIds.ToArray(),
                Succeeded = true,
                Properties = new Dictionary<string, object>
                {
                    { "status", responseStatus },
                    { "error", errors.ToString() },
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
