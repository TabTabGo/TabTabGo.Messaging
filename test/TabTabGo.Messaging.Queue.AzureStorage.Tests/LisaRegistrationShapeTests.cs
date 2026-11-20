using Azure.Storage.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Queue;
using TabTabGo.Messaging.Queue.AzureStorage;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Queue.AzureStorage.Tests;

/// <summary>
/// Registration by type, the way Lisa does it (<c>AddSingleton&lt;IQueueManager, AzureStorageQueueManager&gt;()</c>): two public
/// two-argument constructors must not make the container throw "constructors are ambiguous" (QA bug 1).
/// </summary>
public class LisaRegistrationShapeTests : OfflineTest
{
    private static ServiceProvider Build(bool options, bool client) => DiHelper.Provider(s =>
    {
        if (options) s.Configure<AzureStorageConfiguration>(o => o.ConnectionString = "UseDevelopmentStorage=true");
        if (client) s.AddSingleton(new Mock<QueueServiceClient>().Object);
        s.AddSingleton<IQueueManager, AzureStorageQueueManager>();
    });

    [Fact]
    public void OptionsOnly_Resolves()
    {
        using var provider = Build(options: true, client: false);

        Assert.IsType<AzureStorageQueueManager>(provider.GetRequiredService<IQueueManager>());
    }

    [Fact]
    public async Task OptionsAndClient_UsesTheOptionsPath_AsOn8x()
    {
        // Lisa 2's WebApi and Client.Api register both: the manager must keep using the connection string. A malformed one fails
        // while the QueueClient is built (no network), and the registered service client must never be asked for a queue.
        var service = new Mock<QueueServiceClient>();
        using var provider = DiHelper.Provider(s =>
        {
            s.Configure<AzureStorageConfiguration>(o => o.ConnectionString = "not-a-connection-string");
            s.AddSingleton(service.Object);
            s.AddSingleton<IQueueManager, AzureStorageQueueManager>();
        });

        await Assert.ThrowsAsync<QueueException>(() => provider.GetRequiredService<IQueueManager>().AddToQueue(1, "q"));

        service.Verify(s => s.GetQueueClient(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void ClientRegisteredOnly_ResolvesTheOptionsConstructor()
    {
        using var provider = Build(options: false, client: true);

        Assert.IsType<AzureStorageQueueManager>(provider.GetRequiredService<IQueueManager>());
    }

    [Fact]
    public void TheTypeHasExactlyOnePublicConstructor_TheOptionsOneOf8x()
    {
        var constructor = Assert.Single(typeof(AzureStorageQueueManager).GetConstructors());

        Assert.Equal(new[] { typeof(IOptions<AzureStorageConfiguration>), typeof(Microsoft.Extensions.Logging.ILogger<AzureStorageQueueManager>) },
            constructor.GetParameters().Select(p => p.ParameterType));
    }

    [Fact]
    public async Task Create_UsesTheClient()
    {
        var service = new Mock<QueueServiceClient>();
        var queue = new Mock<Azure.Storage.Queues.QueueClient>();
        service.Setup(s => s.GetQueueClient("q")).Returns(queue.Object);
        queue.Setup(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Mock.Of<Azure.Response>());
        queue.Setup(q => q.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Azure.Response.FromValue(Azure.Storage.Queues.Models.QueuesModelFactory.SendReceipt("id", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "r", DateTimeOffset.UtcNow), Mock.Of<Azure.Response>()));

        var manager = AzureStorageQueueManager.Create(service.Object, new CapturingLogger<AzureStorageQueueManager>());
        await manager.AddToQueue(1, "q");

        service.Verify(s => s.GetQueueClient("q"), Times.Once);
    }

    [Fact]
    public void Create_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => AzureStorageQueueManager.Create(null!, new CapturingLogger<AzureStorageQueueManager>()));
        Assert.Throws<ArgumentNullException>(() => AzureStorageQueueManager.Create(new Mock<QueueServiceClient>().Object, null!));
    }

    [Fact]
    public async Task TheExtensionWithAClient_UsesTheClient()
    {
        var service = new Mock<QueueServiceClient>();
        var queue = new Mock<Azure.Storage.Queues.QueueClient>();
        service.Setup(s => s.GetQueueClient("q")).Returns(queue.Object);
        queue.Setup(q => q.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Mock.Of<Azure.Response>());
        queue.Setup(q => q.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Azure.Response.FromValue(Azure.Storage.Queues.Models.QueuesModelFactory.SendReceipt("id", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "r", DateTimeOffset.UtcNow), Mock.Of<Azure.Response>()));
        using var provider = DiHelper.Provider(s => s.AddTabTabGoAzureStorageQueue(service.Object));

        await provider.GetRequiredService<IQueueManager>().AddToQueue(1, "q");

        service.Verify(s => s.GetQueueClient("q"), Times.Once);
    }
}
