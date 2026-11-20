using Azure.Storage.Queues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TabTabGo.Messaging.Queue;
using TabTabGo.Messaging.Queue.AzureStorage;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Queue.AzureStorage.Tests;

/// <summary>FR-17: <c>AddTabTabGoAzureStorageQueue</c> and <c>Ctor_MissingConnectionString_FailsValidation</c> (MSG-68).</summary>
public class AzureQueueRegistrationTests : OfflineTest
{
    [Fact]
    public async Task AddTabTabGoAzureStorageQueue_Section_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoAzureStorageQueue(DiHelper.Section(("ConnectionString", "UseDevelopmentStorage=true"))));

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.IsType<AzureStorageQueueManager>(provider.GetRequiredService<IQueueManager>());
    }

    [Fact]
    public async Task AddTabTabGoAzureStorageQueue_Action_Registers()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoAzureStorageQueue(o => o.ConnectionString = "UseDevelopmentStorage=true"));

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.IsType<AzureStorageQueueManager>(provider.GetRequiredService<IQueueManager>());
    }

    [Fact]
    public async Task Ctor_MissingConnectionString_FailsValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoAzureStorageQueue(DiHelper.Section()));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("ConnectionString"));
    }

    [Fact]
    public async Task AddTabTabGoAzureStorageQueue_ServiceClient_NeedsNoConnectionString()
    {
        var client = new Mock<QueueServiceClient>().Object;
        using var provider = DiHelper.Provider(s => s.AddTabTabGoAzureStorageQueue(client));

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.IsType<AzureStorageQueueManager>(provider.GetRequiredService<IQueueManager>());
    }

    [Fact]
    public void AddTabTabGoAzureStorageQueue_NullServiceClient_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddTabTabGoAzureStorageQueue((QueueServiceClient)null!));
}
