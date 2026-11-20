using Microsoft.Extensions.Configuration;
using TabTabGo.Messaging.Notification.Expo;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Notification.Expo.</summary>
public static class NotificationExpoServiceCollectionExtensions
{
    /// <summary>Registers the provider from a configuration section; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoExpoNotifications(this IServiceCollection services, IConfiguration section) => throw new NotImplementedException();

    /// <summary>Registers the provider from code; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoExpoNotifications(this IServiceCollection services, Action<ExpoConfiguration> configure) => throw new NotImplementedException();
}
