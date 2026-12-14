using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.Text.Twilio;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Text.Twilio.</summary>
public static class TextTwilioServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="TwilioSmsMessagingClient"/> as <see cref="ITextMessagingClient"/> (scoped). <c>AccountsId</c> and
    /// <c>AuthToken</c> (from your secret store) are required, and so is <c>SenderId</c> or <c>MessagingServiceSid</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="TwilioConfiguration"/>.</param>
    public static IServiceCollection AddTabTabGoTwilioSms(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        services.AddOptions<TwilioConfiguration>().Bind(section);
        return RegisterSms(services);
    }

    /// <summary>Registers the Twilio SMS client with options set in code.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoTwilioSms(this IServiceCollection services, Action<TwilioConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<TwilioConfiguration>().Configure(configure);
        return RegisterSms(services);
    }

    /// <summary>
    /// Registers <see cref="TwilioWhatsAppMessagingClient"/> (scoped, resolved by its own type: WhatsApp is not the default
    /// <see cref="ITextMessagingClient"/>). The same options and validation as the SMS client.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="TwilioConfiguration"/>.</param>
    public static IServiceCollection AddTabTabGoTwilioWhatsApp(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        services.AddOptions<TwilioConfiguration>().Bind(section);
        return RegisterWhatsApp(services);
    }

    /// <summary>Registers the Twilio WhatsApp client with options set in code.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoTwilioWhatsApp(this IServiceCollection services, Action<TwilioConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<TwilioConfiguration>().Configure(configure);
        return RegisterWhatsApp(services);
    }

    private static void Validate(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TwilioConfiguration>, TwilioOptionsValidator>());
        services.AddOptions<TwilioConfiguration>().ValidateOnStart();
    }

    private static IServiceCollection RegisterSms(IServiceCollection services)
    {
        Validate(services);
        services.TryAddScoped<TwilioSmsMessagingClient>();
        services.TryAddScoped<ITextMessagingClient>(p => p.GetRequiredService<TwilioSmsMessagingClient>());
        return services;
    }

    private static IServiceCollection RegisterWhatsApp(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TwilioConfiguration>, TwilioWhatsAppOptionsValidator>());
        services.AddOptions<TwilioConfiguration>().ValidateOnStart();
        services.TryAddScoped<TwilioWhatsAppMessagingClient>();
        return services;
    }

    private sealed class TwilioWhatsAppOptionsValidator : IValidateOptions<TwilioConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, TwilioConfiguration options)
        {
            var failures = new List<string>();
            if (string.IsNullOrWhiteSpace(options.AccountsId)) failures.Add("TwilioConfiguration.AccountsId is required.");
            if (string.IsNullOrWhiteSpace(options.AuthToken)) failures.Add("TwilioConfiguration.AuthToken is required.");
            if (string.IsNullOrWhiteSpace(options.WhatsAppSenderId) && string.IsNullOrWhiteSpace(options.SenderId) && string.IsNullOrWhiteSpace(options.MessagingServiceSid))
            {
                failures.Add("TwilioConfiguration.WhatsAppSenderId, TwilioConfiguration.SenderId or TwilioConfiguration.MessagingServiceSid is required.");
            }

            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }

    private sealed class TwilioOptionsValidator : IValidateOptions<TwilioConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, TwilioConfiguration options)
        {
            var failures = new List<string>();
            if (string.IsNullOrWhiteSpace(options.AccountsId)) failures.Add("TwilioConfiguration.AccountsId is required.");
            if (string.IsNullOrWhiteSpace(options.AuthToken)) failures.Add("TwilioConfiguration.AuthToken is required.");
            if (string.IsNullOrWhiteSpace(options.SenderId) && string.IsNullOrWhiteSpace(options.MessagingServiceSid))
            {
                failures.Add("TwilioConfiguration.SenderId or TwilioConfiguration.MessagingServiceSid is required.");
            }

            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
