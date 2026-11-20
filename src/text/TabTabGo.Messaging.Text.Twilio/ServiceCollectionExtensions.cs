using Microsoft.Extensions.Configuration;
using TabTabGo.Messaging.Text.Twilio;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Text.Twilio.</summary>
public static class TextTwilioServiceCollectionExtensions
{
    /// <summary>Registers the Twilio SMS client from a configuration section.</summary>
    public static IServiceCollection AddTabTabGoTwilioSms(this IServiceCollection services, IConfiguration section) => throw new NotImplementedException();

    /// <summary>Registers the Twilio SMS client from code.</summary>
    public static IServiceCollection AddTabTabGoTwilioSms(this IServiceCollection services, Action<TwilioConfiguration> configure) => throw new NotImplementedException();

    /// <summary>Registers the Twilio WhatsApp client from a configuration section.</summary>
    public static IServiceCollection AddTabTabGoTwilioWhatsApp(this IServiceCollection services, IConfiguration section) => throw new NotImplementedException();

    /// <summary>Registers the Twilio WhatsApp client from code.</summary>
    public static IServiceCollection AddTabTabGoTwilioWhatsApp(this IServiceCollection services, Action<TwilioConfiguration> configure) => throw new NotImplementedException();
}
