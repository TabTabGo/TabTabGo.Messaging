using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Notification.Expo;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Notification.Expo.</summary>
public static class NotificationExpoServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ExpoNotificationProvider"/> as an <see cref="INotificationProvider"/> (singleton), the named
    /// <see cref="HttpClient"/> <see cref="ExpoNotificationProvider.HttpClientName"/> and, when none is registered, the
    /// <see cref="NotificationManager"/> as <see cref="INotificationMessaging"/> (scoped). <c>PushUrl</c> must be an absolute URL and
    /// <c>MaxMessageSendPerRequest</c> 1 to 100.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="ExpoConfiguration"/> (all values have defaults).</param>
    public static IServiceCollection AddTabTabGoExpoNotifications(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        services.AddOptions<ExpoConfiguration>().Bind(section);
        return Register(services);
    }

    /// <summary>Registers the Expo provider with options set in code.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoExpoNotifications(this IServiceCollection services, Action<ExpoConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<ExpoConfiguration>().Configure(configure);
        return Register(services);
    }

    private static IServiceCollection Register(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ExpoConfiguration>, ExpoOptionsValidator>());
        services.AddOptions<ExpoConfiguration>().ValidateOnStart();
        services.AddHttpClient(ExpoNotificationProvider.HttpClientName);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<INotificationProvider, ExpoNotificationProvider>());
        services.TryAddScoped<INotificationMessaging, NotificationManager>();
        return services;
    }

    private sealed class ExpoOptionsValidator : IValidateOptions<ExpoConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, ExpoConfiguration options)
        {
            var failures = new List<string>();
            if (!Uri.TryCreate(options.PushUrl, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")) failures.Add("ExpoConfiguration.PushUrl must be an absolute http or https URL.");
            if (options.MaxMessageSendPerRequest is < 1 or > 100) failures.Add("ExpoConfiguration.MaxMessageSendPerRequest must be between 1 and 100.");
            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
