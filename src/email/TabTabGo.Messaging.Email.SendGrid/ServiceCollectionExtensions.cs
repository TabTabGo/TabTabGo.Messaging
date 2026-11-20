using Microsoft.Extensions.Configuration;
using TabTabGo.Messaging.Email.SendGrid;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Email.SendGrid.</summary>
public static class EmailSendGridServiceCollectionExtensions
{
    /// <summary>Registers the provider from a configuration section; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoSendGridEmail(this IServiceCollection services, IConfiguration section) => throw new NotImplementedException();

    /// <summary>Registers the provider from code; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoSendGridEmail(this IServiceCollection services, Action<SendGridConfiguration> configure) => throw new NotImplementedException();
}
