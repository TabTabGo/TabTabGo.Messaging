using Microsoft.Extensions.Configuration;
using TabTabGo.Messaging.Email;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Email.Imap.</summary>
public static class EmailImapServiceCollectionExtensions
{
    /// <summary>Registers the provider from a configuration section; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoImapEmail(this IServiceCollection services, IConfiguration section) => throw new NotImplementedException();

    /// <summary>Registers the provider from code; required options are validated at start-up.</summary>
    public static IServiceCollection AddTabTabGoImapEmail(this IServiceCollection services, Action<EmailConfiguration> configure) => throw new NotImplementedException();
}
