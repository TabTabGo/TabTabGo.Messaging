using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using Twilio.Clients;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Types;

namespace TabTabGo.Messaging.Text.Twilio;

/// <summary>
/// Twilio WhatsApp (text only). Same contract as <see cref="TwilioSmsMessagingClient"/>; numbers are sent as
/// <c>whatsapp:&lt;number&gt;</c> and the messaging service Sid is honoured. The sender is the message's own, else
/// <see cref="TwilioConfiguration.WhatsAppSenderId"/>, else <see cref="TextConfiguration.SenderId"/>.
/// </summary>
public class TwilioWhatsAppMessagingClient : BaseTextMessagingClient
{
    private readonly TwilioConfiguration _options;
    private readonly Lazy<ITwilioRestClient> _restClient;
    private readonly ILogger _twilioLogger;

    /// <summary>Creates the client. The 10.0.0 constructor: callers compiled against it keep binding; it logs under the category of <paramref name="logger"/>.</summary>
    public TwilioWhatsAppMessagingClient(IOptions<TwilioConfiguration> options, ILogger<TwilioSmsMessagingClient> logger,
        IMessageService<TextMessage>? messageService)
        : this(options, logger, messageService, (ILoggerFactory?)null)
    {
    }

    /// <summary>
    /// Chosen by dependency injection (it has the most parameters). When <paramref name="loggerFactory"/> is available the client
    /// logs under its own category, <c>ILogger&lt;TwilioWhatsAppMessagingClient&gt;</c>, instead of the SMS client's. A call with two
    /// arguments binds here; the message service is required in source on the constructor above so the two never compete (CS0121).
    /// </summary>
    public TwilioWhatsAppMessagingClient(IOptions<TwilioConfiguration> options, ILogger<TwilioSmsMessagingClient> logger,
        IMessageService<TextMessage>? messageService = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory?.CreateLogger<TwilioWhatsAppMessagingClient>() ?? (ILogger<BaseTextMessagingClient>)logger, messageService,
            TwilioRestClientFactory.Create)
    {
    }

    /// <summary>Test seam (InternalsVisibleTo): a fake REST client.</summary>
    internal TwilioWhatsAppMessagingClient(IOptions<TwilioConfiguration> options, ILogger<BaseTextMessagingClient> logger,
        IMessageService<TextMessage>? messageService, ITwilioRestClient restClient)
        : this(options, logger, messageService, _ => restClient)
    {
    }

    /// <summary>Test seam (InternalsVisibleTo): how the REST client is built from the options.</summary>
    internal TwilioWhatsAppMessagingClient(IOptions<TwilioConfiguration> options, ILogger<BaseTextMessagingClient> logger,
        IMessageService<TextMessage>? messageService, Func<TwilioConfiguration, ITwilioRestClient> restClientFactory)
        : base(logger, messageService)
    {
        _options = options.Value;
        _twilioLogger = logger;
        _restClient = new Lazy<ITwilioRestClient>(() => restClientFactory(_options), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    // A configured sender may already carry the channel prefix (whatsapp:+1...): it is added only when missing, for the sender and the recipient.
    internal static string WithPrefix(string? number)
    {
        var value = (number ?? string.Empty).Trim();
        // Twilio documents the lower-case channel prefix: a prefix given in any case is normalised to it (R92 d).
        const string prefix = "whatsapp:";
        return value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? prefix + value[prefix.Length..] : prefix + value;
    }

    /// <summary>The REST client in use (tests).</summary>
    internal ITwilioRestClient RestClient => _restClient.Value;

    /// <inheritdoc />
    public override Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
        ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null, string? from = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        // A WhatsApp sender (a number enabled for WhatsApp) is usually not the SMS sender: WhatsAppSenderId wins, SenderId is the fallback.
        if (string.IsNullOrEmpty(from)) from = string.IsNullOrWhiteSpace(_options.WhatsAppSenderId) ? _options.SenderId : _options.WhatsAppSenderId;

        CreateMessageOptions Build(string to)
        {
            var messageOptions = new CreateMessageOptions(new PhoneNumber(WithPrefix(to))) { Body = body };
            if (string.IsNullOrEmpty(_options.MessagingServiceSid))
            {
                messageOptions.From = new PhoneNumber(WithPrefix(from));
            }
            else
            {
                messageOptions.MessagingServiceSid = _options.MessagingServiceSid;
            }

            return messageOptions;
        }

        return TwilioSender.SendAsync(_restClient.Value, recipients, Build, "WhatsApp", _twilioLogger, cancellationToken);
    }
}
