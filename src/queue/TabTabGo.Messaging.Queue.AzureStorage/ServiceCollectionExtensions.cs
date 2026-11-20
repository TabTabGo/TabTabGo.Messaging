using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Azure.Storage.Queues;
using TabTabGo.Messaging.Queue;
using TabTabGo.Messaging.Queue.AzureStorage;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Queue.AzureStorage.</summary>
public static class QueueAzureStorageServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="AzureStorageQueueManager"/> as <see cref="IQueueManager"/> (singleton). <c>ConnectionString</c>
    /// (from your secret store) is required.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="section">The configuration section that holds the <see cref="AzureStorageConfiguration"/>.</param>
    public static IServiceCollection AddTabTabGoAzureStorageQueue(this IServiceCollection services, IConfiguration section)
    {
        ArgumentNullException.ThrowIfNull(section);
        services.AddOptions<AzureStorageConfiguration>().Bind(section);
        return RegisterWithConnectionString(services);
    }

    /// <summary>Registers the queue manager with options set in code.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    public static IServiceCollection AddTabTabGoAzureStorageQueue(this IServiceCollection services, Action<AzureStorageConfiguration> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<AzureStorageConfiguration>().Configure(configure);
        return RegisterWithConnectionString(services);
    }

    /// <summary>Registers the queue manager over a host-built <see cref="QueueServiceClient"/> (managed identity); no connection string is needed.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="client">The service client.</param>
    public static IServiceCollection AddTabTabGoAzureStorageQueue(this IServiceCollection services, QueueServiceClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        services.TryAddSingleton<IQueueManager>(p => new AzureStorageQueueManager(client,
            p.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AzureStorageQueueManager>>()));
        return services;
    }

    private static IServiceCollection RegisterWithConnectionString(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AzureStorageConfiguration>, AzureOptionsValidator>());
        services.AddOptions<AzureStorageConfiguration>().ValidateOnStart();
        services.TryAddSingleton<IQueueManager>(p => new AzureStorageQueueManager(p.GetRequiredService<IOptions<AzureStorageConfiguration>>(),
            p.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AzureStorageQueueManager>>()));
        return services;
    }

    private sealed class AzureOptionsValidator : IValidateOptions<AzureStorageConfiguration>
    {
        public ValidateOptionsResult Validate(string? name, AzureStorageConfiguration options) =>
            string.IsNullOrWhiteSpace(options.ConnectionString) ? ValidateOptionsResult.Fail("AzureStorageConfiguration.ConnectionString is required.") : ValidateOptionsResult.Success;
    }
}
