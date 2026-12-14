using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.Queue.AzureStorage;
using TabTabGo.Messaging.Text.SmartSmsGateway;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>
/// Spec rev 25, R111: the model accessors, the public two-argument NotificationManager.SendMessage and the public provider
/// constructors that no unit test reached before. Constructing a provider must not open a connection (OfflineTest).
/// </summary>
public class PublicSurfaceMethodTests : OfflineTest
{
    [Fact]
    public void Message_AuditAndThreadProperties_ReadBackWhatWasSet()
    {
        var created = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
        var original = new EmailMessage { Subject = "original" };

        var message = new EmailMessage
        {
            CreatedDate = created,
            UpdatedDate = created.AddMinutes(5),
            Source = "unit-test",
            Status = "Sent",
            ReplayTo = original,
        };

        Assert.Equal(created, message.CreatedDate);
        Assert.Equal(created.AddMinutes(5), message.UpdatedDate);
        Assert.Equal("unit-test", message.Source);
        Assert.Equal("Sent", message.Status);
        Assert.Same(original, message.ReplayTo);
    }

    [Fact]
    public async Task NotificationManager_SendMessage_TwoArguments_SendsAndRecordsTheMessage()
    {
        var provider = new Mock<INotificationProvider>();
        provider.SetupGet(p => p.Provider).Returns("Expo");
        provider.Setup(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<MobileParticipant> users, NotificationMessage _, CancellationToken _) =>
                users.ToDictionary(u => u, _ => new MessageResult { Succeeded = true }));
        var service = new RecordingMessageService<NotificationMessage>();
        var manager = new NotificationManager(NullLogger<NotificationManager>.Instance, new[] { provider.Object }, service);
        var message = new NotificationMessage { Subject = "Title", Body = "Body" };
        message.Participants.Add(new MobileParticipant { Token = "device-1" });

        Assert.True(await manager.SendMessage(message, CancellationToken.None));

        Assert.Equal(new[] { MessageEvent.Sent }, service.Events);
    }

    [Fact]
    public void ExpoConfiguration_GetReceiptsUrl_ReadsBackWhatWasSet()
    {
        var configuration = new ExpoConfiguration { GetReceiptsUrl = "https://push.example.test/receipts" };

        Assert.Equal("https://push.example.test/receipts", configuration.GetReceiptsUrl);
    }

    [Fact]
    public void ExpoNotificationProvider_PublicConstructor_IsTheExpoProvider() =>
        Assert.Equal("Expo", new ExpoNotificationProvider(Options.Create(new ExpoConfiguration())).Provider);

    [Fact]
    public void AzureStorageQueueManager_PublicConstructor_DoesNotConnect() =>
        Assert.NotNull(new AzureStorageQueueManager(
            Options.Create(new AzureStorageConfiguration { ConnectionString = "UseDevelopmentStorage=true" }),
            NullLogger<AzureStorageQueueManager>.Instance));

    [Fact]
    public void SmartSmsGatewayMessagingClient_PublicConstructor_DoesNotConnect() =>
        Assert.NotNull(new SmartSmsGatewayMessagingClient(
            Options.Create(new SmartSmsGatewayConfiguration { RequestUrl = "https://sms.example.test/send", SenderId = "SENDER" }),
            NullLogger<SmartSmsGatewayMessagingClient>.Instance));
}
