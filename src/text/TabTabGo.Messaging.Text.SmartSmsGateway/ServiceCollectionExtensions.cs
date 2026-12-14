using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.Text.SmartSmsGateway;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Text.SmartSmsGateway.</summary>
public static class TextSmartSmsGatewayServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SmartSmsGatewayMessagingClient"/> as <see cref="ITextMessagingClient"/> (scoped) and the named
    /// <see cref="HttpClient"/> <see cref="SmartSmsGatewayMessagingClient.HttpClientName"/>. <c>Username</c>, <c>Password</c> (from
    /// your secret store) and an absolute <c>RequestUrl</c> are required.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="SmartSmsGatewayConfiguration"/>.</param>
    public static IServiceCollection AddTabTabGoSmartSmsGateway(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        services.AddOptions<SmartSmsGatewayConfiguration>().Bind(section);
        return Register(services);
    }

    /// <summary>Registers the SmartSmsGateway client with options set in code.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoSmartSmsGateway(this IServiceCollection services, Action<SmartSmsGatewayConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<SmartSmsGatewayConfiguration>().Configure(configure);
        return Register(services);
    }

    private static IServiceCollection Register(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SmartSmsGatewayConfiguration>, SmartSmsOptionsValidator>());
        services.AddOptions<SmartSmsGatewayConfiguration>().ValidateOnStart();
        services.AddHttpClient(SmartSmsGatewayMessagingClient.HttpClientName);
        services.TryAddScoped<SmartSmsGatewayMessagingClient>();
        services.TryAddScoped<ITextMessagingClient>(p => p.GetRequiredService<SmartSmsGatewayMessagingClient>());
        return services;
    }

    private sealed class SmartSmsOptionsValidator : IValidateOptions<SmartSmsGatewayConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, SmartSmsGatewayConfiguration options)
        {
            var failures = new List<string>();
            if (string.IsNullOrWhiteSpace(options.Username)) failures.Add("SmartSmsGatewayConfiguration.Username is required.");
            if (string.IsNullOrWhiteSpace(options.Password)) failures.Add("SmartSmsGatewayConfiguration.Password is required.");
            if (!Uri.TryCreate(options.RequestUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps) failures.Add("SmartSmsGatewayConfiguration.RequestUrl must be an absolute https URL (the request carries the gateway credentials).");
            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
