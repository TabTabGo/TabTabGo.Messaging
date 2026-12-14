using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.SendGrid;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Email.SendGrid.</summary>
public static class EmailSendGridServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SendGridEmailMessagingClient"/> as <see cref="IEmailMessagingClient"/> (scoped) and the named
    /// <see cref="HttpClient"/> <see cref="SendGridEmailMessagingClient.HttpClientName"/>. <c>ApiKey</c> (from your secret store) is required.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="SendGridConfiguration"/>.</param>
    public static IServiceCollection AddTabTabGoSendGridEmail(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        services.AddOptions<SendGridConfiguration>().Bind(section);
        return Register(services);
    }

    /// <summary>Registers the SendGrid client with options set in code.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoSendGridEmail(this IServiceCollection services, Action<SendGridConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<SendGridConfiguration>().Configure(configure);
        return Register(services);
    }

    private static IServiceCollection Register(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SendGridConfiguration>, SendGridOptionsValidator>());
        services.AddOptions<SendGridConfiguration>().ValidateOnStart();
        services.AddHttpClient(SendGridEmailMessagingClient.HttpClientName);
        services.TryAddScoped<SendGridEmailMessagingClient>();
        services.TryAddScoped<IEmailMessagingClient>(p => p.GetRequiredService<SendGridEmailMessagingClient>());
        return services;
    }

    private sealed class SendGridOptionsValidator : IValidateOptions<SendGridConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, SendGridConfiguration options) =>
            string.IsNullOrWhiteSpace(options.ApiKey) ? ValidateOptionsResult.Fail("SendGridConfiguration.ApiKey is required.") : ValidateOptionsResult.Success;
    }
}
