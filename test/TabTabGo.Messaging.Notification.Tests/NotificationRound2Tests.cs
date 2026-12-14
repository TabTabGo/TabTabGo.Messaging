using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Notification.Tests;

/// <summary>Round-2 fixes of <see cref="NotificationManager"/>: the failure status and its token.</summary>
public class NotificationRound2Tests : OfflineTest
{
    private static NotificationManager Manager(RecordingMessageService<NotificationMessage> service, Func<CancellationToken, Task<IDictionary<MobileParticipant, MessageResult>>> push)
    {
        var provider = new Mock<INotificationProvider>();
        provider.SetupGet(p => p.Provider).Returns("Expo");
        provider.Setup(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Returns((IEnumerable<MobileParticipant> _, NotificationMessage _, CancellationToken t) => push(t));
        return new NotificationManager(NullLogger<NotificationManager>.Instance, new[] { provider.Object }, service);
    }

    private static MobileParticipant Device() => new() { DisplayName = "User", Token = "t1", NotificationProvider = "Expo" };

    [Fact]
    public async Task Notify_FailingStatusServiceOnFail_DoesNotMaskTheOriginalException()
    {
        var service = new RecordingMessageService<NotificationMessage> { ThrowOn = e => e == MessageEvent.Fail };
        var manager = Manager(service, _ => throw new InvalidOperationException("provider down"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => manager.Notify(new[] { Device() }, "body", "title"));

        Assert.Equal("provider down", ex.Message);
        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
    }

    [Fact]
    public async Task Notify_FailIsRecordedWithNone()
    {
        var service = new RecordingMessageService<NotificationMessage>();
        using var cts = new CancellationTokenSource();
        var manager = Manager(service, _ =>
        {
            cts.Cancel();
            throw new InvalidOperationException("provider down");
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.Notify(new[] { Device() }, "body", "title", cancellationToken: cts.Token));

        Assert.Equal(CancellationToken.None, service.StatusTokens[service.Events.IndexOf(MessageEvent.Fail)]);
    }

    [Fact]
    public async Task Notify_Cancelled_RecordsFailWithNone_AndRethrowsTheCancellationUnwrapped()
    {
        var service = new RecordingMessageService<NotificationMessage>();
        using var cts = new CancellationTokenSource();
        var manager = Manager(service, _ =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manager.Notify(new[] { Device() }, "body", "title", cancellationToken: cts.Token));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
        Assert.Equal(CancellationToken.None, service.StatusTokens[service.Events.IndexOf(MessageEvent.Fail)]);
    }

    [Fact]
    public async Task Notify_CancelledAndTheFailStatusThrows_StillRethrowsTheCancellation()
    {
        var service = new RecordingMessageService<NotificationMessage> { ThrowOn = e => e == MessageEvent.Fail };
        using var cts = new CancellationTokenSource();
        var manager = Manager(service, _ =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manager.Notify(new[] { Device() }, "body", "title", cancellationToken: cts.Token));
    }
}
