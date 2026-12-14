using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>8.0.1 review round: Notify honours save, Expo transport failures are sanitised.</summary>
public class ReviewRound801Tests : OfflineTest
{
    private static NotificationManager Manager(IMessageService<NotificationMessage> service)
    {
        var provider = new Mock<INotificationProvider>();
        provider.SetupGet(p => p.Provider).Returns("Expo");
        provider.Setup(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<MobileParticipant> users, NotificationMessage _, CancellationToken _) =>
            {
                var map = new Dictionary<MobileParticipant, MessageResult>(ReferenceEqualityComparer.Instance);
                foreach (var u in users) map.Add(u, new MessageResult { Succeeded = true });
                return (IDictionary<MobileParticipant, MessageResult>)map;
            });
        return new NotificationManager(NullLogger<NotificationManager>.Instance, new[] { provider.Object }, service);
    }

    [Fact]
    public async Task Notify_Single_SaveFalse_RecordsNoStatus()
    {
        var service = new RecordingMessageService<NotificationMessage>();

        Assert.True(await Manager(service).Notify(new MobileParticipant { Token = "t" }, "b", "t", save: false));

        Assert.Empty(service.Events);
    }

    [Fact]
    public async Task Notify_Many_SaveFalse_RecordsNoStatus()
    {
        var service = new RecordingMessageService<NotificationMessage>();

        Assert.True(await Manager(service).Notify(new[] { new MobileParticipant { Token = "t" } }, "b", "t", save: false));

        Assert.Empty(service.Events);
    }

    [Fact]
    public async Task Notify_SaveTrue_RecordsSent_ForBothOverloads()
    {
        var one = new RecordingMessageService<NotificationMessage>();
        var many = new RecordingMessageService<NotificationMessage>();

        await Manager(one).Notify(new MobileParticipant { Token = "t" }, "b", "t");
        await Manager(many).Notify(new[] { new MobileParticipant { Token = "t" } }, "b", "t");

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, one.Events);
        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, many.Events);
    }

    [Fact]
    public async Task Push_TransportFailure_ResultExceptionIsSanitised()
    {
        var handler = new RecordedHttpMessageHandler().Throw(new HttpRequestException("POST failed for ExponentPushToken[abcdefghijklmnopqrstuv] to +971501234567"));
        var provider = new ExpoNotificationProvider(Options.Create(new ExpoConfiguration { PushUrl = "https://push.example.test/send" }),
            () => new HttpClient(handler, disposeHandler: false));
        var user = new MobileParticipant { Token = "abcdefghijklmnopqrstuv" };

        var results = await provider.PushNotification(new[] { user }, new NotificationMessage { Subject = "t", Body = "b" });

        var failure = results[user];
        Assert.False(failure.Succeeded);
        Assert.IsNotType<HttpRequestException>(failure.Exception);
        Assert.DoesNotContain("abcdefghijklmnopqrstuv", failure.Exception!.ToString());
        Assert.DoesNotContain("971501234567", failure.Exception.ToString());
    }
}
