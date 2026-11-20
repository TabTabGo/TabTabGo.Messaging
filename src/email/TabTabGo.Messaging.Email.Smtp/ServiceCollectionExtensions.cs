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
    /// must be 0 to 65535 and <c>Timeout</c> positive; a failure stops the host at start-up.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="EmailConfiguration"/>.</param>
    public static IServiceCollection AddTabTabGoSmtpEmail(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        services.AddOptions<EmailConfiguration>().Bind(section);
        return Register(services);
    }

    /// <summary>Registers the SMTP client with options set in code; see <see cref="AddTabTabGoSmtpEmail(IServiceCollection, IConfiguration)"/>.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoSmtpEmail(this IServiceCollection services, Action<EmailConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<EmailConfiguration>().Configure(configure);
        return Register(services);
    }

    private static IServiceCollection Register(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<EmailConfiguration>, SmtpOptionsValidator>());
        services.AddOptions<EmailConfiguration>().ValidateOnStart();
        services.TryAddSingleton<ISmtpClientFactory, SmtpClientFactory>();
        services.TryAddScoped<SmtpEmailMessagingClient>(p => new SmtpEmailMessagingClient(
            p.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SmtpEmailMessagingClient>>(), p.GetRequiredService<IOptions<EmailConfiguration>>(),
            p.GetService<IMessageService<EmailMessage>>(), p.GetRequiredService<ISmtpClientFactory>()));
        services.TryAddScoped<IEmailMessagingClient>(p => p.GetRequiredService<SmtpEmailMessagingClient>());
        return services;
    }

    private sealed class SmtpOptionsValidator : IValidateOptions<EmailConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, EmailConfiguration options)
        {
            var failures = new List<string>();
            if (string.IsNullOrWhiteSpace(options.Server)) failures.Add("EmailConfiguration.Server is required.");
            if (options.ServerPort is < 0 or > 65535) failures.Add("EmailConfiguration.ServerPort must be between 0 and 65535.");
            if (options.Timeout <= TimeSpan.Zero) failures.Add("EmailConfiguration.Timeout must be positive.");
            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
