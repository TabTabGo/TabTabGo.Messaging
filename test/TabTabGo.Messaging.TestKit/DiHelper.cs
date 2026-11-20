using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TabTabGo.Messaging.TestKit;

/// <summary>Builds configuration sections and service providers for the registration tests.</summary>
public static class DiHelper
{
    /// <summary>An in-memory configuration section.</summary>
    public static IConfiguration Section(params (string Key, string? Value)[] items) =>
        new ConfigurationBuilder().AddInMemoryCollection(items.ToDictionary(i => i.Key, i => i.Value)).Build();

    /// <summary>A provider with logging and the registrations made by <paramref name="register"/>.</summary>
    public static ServiceProvider Provider(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        register(services);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false });
    }

    /// <summary>Runs the start-up option validation (what <c>ValidateOnStart</c> triggers in a host; async on .NET 11) and returns its failure messages.</summary>
    public static async Task<IReadOnlyList<string>> StartupFailuresAsync(IServiceProvider provider)
    {
        try
        {
            if (provider.GetService<IAsyncStartupValidator>() is { } validator)
            {
                await validator.ValidateAsync(CancellationToken.None);
            }

            return Array.Empty<string>();
        }
        catch (OptionsValidationException ex)
        {
            return ex.Failures.ToList();
        }
    }
}
