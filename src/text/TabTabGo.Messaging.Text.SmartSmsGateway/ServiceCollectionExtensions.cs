using Microsoft.Extensions.Configuration;
using TabTabGo.Messaging.Text.SmartSmsGateway;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Text.SmartSmsGateway.</summary>
public static class TextSmartSmsGatewayServiceCollectionExtensions
{
    /// <summary>Registers the provider from a configuration section; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoSmartSmsGateway(this IServiceCollection services, IConfiguration section) => throw new NotImplementedException();

    /// <summary>Registers the provider from code; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoSmartSmsGateway(this IServiceCollection services, Action<SmartSmsGatewayConfiguration> configure) => throw new NotImplementedException();
}
