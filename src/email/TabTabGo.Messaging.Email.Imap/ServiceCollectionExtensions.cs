using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Email.Imap;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Email.Imap.</summary>
public static class EmailImapServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ImapEmailMessagingClient"/> (scoped; the container disposes it) and the <see cref="IImapClientFactory"/>.
    /// <c>Server</c>, <c>UserName</c> and <c>Password</c> are required; a failure stops the host at start-up.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="EmailConfiguration"/>.</param>
    public static IServiceCollection AddTabTabGoImapEmail(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        MirrorLegacyOptions(services, o => o.Bind(section));
        services.AddOptions<ImapConfiguration>().Bind(section);
        return Register(services);
    }

    /// <summary>Registers the IMAP client with options set in code.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoImapEmail(this IServiceCollection services, Action<EmailConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        MirrorLegacyOptions(services, o => o.Configure(configure));
        services.AddOptions<ImapConfiguration>().Configure(configure);
        return Register(services);
    }

    private static IServiceCollection Register(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ImapConfiguration>, ImapOptionsValidator>());
        services.AddOptions<ImapConfiguration>().ValidateOnStart();
        services.TryAddSingleton<IImapClientFactory, ImapClientFactory>();
        services.TryAddScoped<ImapEmailMessagingClient>(p => new ImapEmailMessagingClient(new OptionsWrapper<EmailConfiguration>(p.GetRequiredService<IOptions<ImapConfiguration>>().Value),
            p.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ImapEmailMessagingClient>>(), p.GetService<IMessageService<EmailMessage>>(),
            p.GetRequiredService<IImapClientFactory>()));
        return services;
    }

    // IOptions<EmailConfiguration> kept for 10.0 callers that read it: it mirrors the first provider registered and is never used by
    // the clients, so a host that registers SMTP and IMAP with different servers gets two separate option sets.
    private static void MirrorLegacyOptions(IServiceCollection services, Action<OptionsBuilder<EmailConfiguration>> bind)
    {
        if (!services.Any(d => d.ServiceType == typeof(IConfigureOptions<EmailConfiguration>)))
        {
            bind(services.AddOptions<EmailConfiguration>());
        }
    }

    private sealed class ImapOptionsValidator : IValidateOptions<ImapConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, ImapConfiguration options)
        {
            var failures = new List<string>();
            if (string.IsNullOrWhiteSpace(options.Server)) failures.Add("EmailConfiguration.Server is required.");
            if (string.IsNullOrWhiteSpace(options.UserName)) failures.Add("EmailConfiguration.UserName is required.");
            if (string.IsNullOrWhiteSpace(options.Password)) failures.Add("EmailConfiguration.Password is required.");
            if (options.ServerPort is < 0 or > 65535) failures.Add("EmailConfiguration.ServerPort must be between 0 and 65535.");
            // MailKit takes a positive number of milliseconds (-1 would mean infinite, which the client never sets): start-up fails here, not when the client is resolved.
            // The client passes whole milliseconds to MailKit: a positive value below 1 ms would truncate to 0, which MailKit refuses.
            if (options.Timeout < TimeSpan.FromMilliseconds(1)) failures.Add("EmailConfiguration.Timeout must be positive (at least 1 millisecond).");
            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
