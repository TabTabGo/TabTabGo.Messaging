using Microsoft.Extensions.Configuration;
using TabTabGo.Messaging.Email;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Email.Smtp.</summary>
public static class EmailSmtpServiceCollectionExtensions
{
    /// <summary>Registers the provider from a configuration section; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoSmtpEmail(this IServiceCollection services, IConfiguration section) => throw new NotImplementedException();

    /// <summary>Registers the provider from code; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoSmtpEmail(this IServiceCollection services, Action<EmailConfiguration> configure) => throw new NotImplementedException();
}
