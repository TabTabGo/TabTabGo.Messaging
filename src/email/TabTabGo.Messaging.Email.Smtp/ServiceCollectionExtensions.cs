using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Email.Smtp;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Email.Smtp.</summary>
public static class EmailSmtpServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SmtpEmailMessagingClient"/> as <see cref="IEmailMessagingClient"/> (scoped) and the
    /// <see cref="ISmtpClientFactory"/> (singleton, kept if one is already registered). <c>Server</c> is required, <c>ServerPort</c>
    /// must be 0 to 65535 and <c>Timeout</c> at least 1 millisecond; a failure stops the host at start-up.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="EmailConfiguration"/>.</param>
    public static IServiceCollection AddTabTabGoSmtpEmail(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        MirrorLegacyOptions(services, o => o.Bind(section));
        services.AddOptions<SmtpConfiguration>().Bind(section);
        return Register(services);
    }

    /// <summary>Registers the SMTP client with options set in code; see <see cref="AddTabTabGoSmtpEmail(IServiceCollection, IConfiguration)"/>.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoSmtpEmail(this IServiceCollection services, Action<EmailConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        MirrorLegacyOptions(services, o => o.Configure(configure));
        services.AddOptions<SmtpConfiguration>().Configure(configure);
        return Register(services);
    }

    private static IServiceCollection Register(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SmtpConfiguration>, SmtpOptionsValidator>());
        services.AddOptions<SmtpConfiguration>().ValidateOnStart();
        services.TryAddSingleton<ISmtpClientFactory, SmtpClientFactory>();
        services.TryAddScoped<SmtpEmailMessagingClient>(p => new SmtpEmailMessagingClient(
            p.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SmtpEmailMessagingClient>>(), new OptionsWrapper<EmailConfiguration>(p.GetRequiredService<IOptions<SmtpConfiguration>>().Value),
            p.GetService<IMessageService<EmailMessage>>(), p.GetRequiredService<ISmtpClientFactory>()));
        services.TryAddScoped<IEmailMessagingClient>(p => p.GetRequiredService<SmtpEmailMessagingClient>());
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

    private sealed class SmtpOptionsValidator : IValidateOptions<SmtpConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, SmtpConfiguration options)
        {
            var failures = new List<string>();
            if (string.IsNullOrWhiteSpace(options.Server)) failures.Add("EmailConfiguration.Server is required.");
            if (options.ServerPort is < 0 or > 65535) failures.Add("EmailConfiguration.ServerPort must be between 0 and 65535.");
            // The client passes whole milliseconds to MailKit: a positive value below 1 ms would truncate to 0, which MailKit refuses.
            if (options.Timeout < TimeSpan.FromMilliseconds(1)) failures.Add("EmailConfiguration.Timeout must be positive (at least 1 millisecond).");
            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
