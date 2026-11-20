using Azure.Storage.Queues;
using Microsoft.Extensions.Configuration;
using TabTabGo.Messaging.Queue.AzureStorage;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of TabTabGo.Messaging.Queue.AzureStorage.</summary>
public static class QueueAzureStorageServiceCollectionExtensions
{
    /// <summary>Registers the queue manager from a configuration section (connection string).</summary>
    public static IServiceCollection AddTabTabGoAzureStorageQueue(this IServiceCollection services, IConfiguration section) => throw new NotImplementedException();

    /// <summary>Registers the queue manager from code (connection string).</summary>
    public static IServiceCollection AddTabTabGoAzureStorageQueue(this IServiceCollection services, Action<AzureStorageConfiguration> configure) => throw new NotImplementedException();

    /// <summary>Registers the queue manager over a host-built <see cref="QueueServiceClient"/> (managed identity).</summary>
    public static IServiceCollection AddTabTabGoAzureStorageQueue(this IServiceCollection services, QueueServiceClient client) => throw new NotImplementedException();
}
