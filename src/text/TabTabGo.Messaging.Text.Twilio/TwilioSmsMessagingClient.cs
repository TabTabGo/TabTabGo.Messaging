using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using Twilio.Clients;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Types;

namespace TabTabGo.Messaging.Text.Twilio;

/// <summary>
/// Twilio SMS. Each client owns one <see cref="ITwilioRestClient"/> built from its own options (never the process-global
/// <c>TwilioClient.Init</c>), so two accounts can send in parallel. <c>SendText</c> returns the Sids; a partial failure is
/// counted in <c>Properties["failed"]</c>; a total failure is a sanitised <see cref="Exceptions.MessageException"/> whose code is
/// <c>TWILIO_&lt;code&gt;</c>.
/// </summary>
public class TwilioSmsMessagingClient : BaseTextMessagingClient
{
    private readonly TwilioConfiguration _options;
    private readonly Lazy<ITwilioRestClient> _restClient;
    private readonly ILogger _twilioLogger;

    /// <summary>Creates the client.</summary>
    public TwilioSmsMessagingClient(IOptions<TwilioConfiguration> options, ILogger<TwilioSmsMessagingClient> logger,
        IMessageService<TextMessage>? messageService = null)
        : this(options, logger, messageService, TwilioRestClientFactory.Create)
    {
    }

    /// <summary>Test seam (InternalsVisibleTo): a fake REST client.</summary>
    internal TwilioSmsMessagingClient(IOptions<TwilioConfiguration> options, ILogger<TwilioSmsMessagingClient> logger,
        IMessageService<TextMessage>? messageService, ITwilioRestClient restClient)
        : this(options, logger, messageService, _ => restClient)
    {
    }

    /// <summary>Test seam (InternalsVisibleTo): how the REST client is built from the options.</summary>
    internal TwilioSmsMessagingClient(IOptions<TwilioConfiguration> options, ILogger<TwilioSmsMessagingClient> logger,
        IMessageService<TextMessage>? messageService, Func<TwilioConfiguration, ITwilioRestClient> restClientFactory)
        : base(logger, messageService)
    {
        _options = options.Value;
        _twilioLogger = logger;
        _restClient = new Lazy<ITwilioRestClient>(() => restClientFactory(_options), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The REST client in use (tests).</summary>
    internal ITwilioRestClient RestClient => _restClient.Value;

    /// <inheritdoc />
    public override Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
        ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null,
        string? from = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        if (string.IsNullOrEmpty(from)) from = _options.SenderId;

        CreateMessageOptions Build(string to)
        {
            var messageOptions = new CreateMessageOptions(new PhoneNumber(to)) { Body = body };
            if (string.IsNullOrEmpty(_options.MessagingServiceSid))
            {
                messageOptions.From = new PhoneNumber(from);
            }
            else
            {
                messageOptions.MessagingServiceSid = _options.MessagingServiceSid;
            }

            return messageOptions;
        }

        return TwilioSender.SendAsync(_restClient.Value, recipients, Build, "SMS", _twilioLogger, cancellationToken);
    }
}
