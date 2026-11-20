using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>8.0.1: Expo provider (MSG-31, MSG-61) and NotificationManager (MSG-55, Broadcast(string)).</summary>
public class Backport801NotificationTests : OfflineTest
{
    private static ExpoNotificationProvider Expo(RecordedHttpMessageHandler handler, int batchSize = 100) => new(
        Options.Create(new ExpoConfiguration { PushUrl = "https://push.example.test/send", MaxMessageSendPerRequest = batchSize }),
        () => new HttpClient(handler, disposeHandler: false));

    private static string Tickets(params string[] ids) =>
        "{\"data\":[" + string.Join(",", ids.Select(i => $"{{\"status\":\"ok\",\"id\":\"{i}\"}}")) + "]}";

    private static NotificationMessage Message() => new() { Subject = "Title", Body = "Body" };

    // ---- MSG-31 --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Push_SameUserTwoDevices_NoDuplicateKey()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("t1", "t2"));
        var phone = new MobileParticipant { DisplayName = "Sam", Email = "sam@example.test", Token = "phone-1" };
        var tablet = new MobileParticipant { DisplayName = "Sam", Email = "sam@example.test", Token = "tablet-1" };

        var results = await Expo(handler).PushNotification(new[] { phone, tablet }, Message());

        Assert.Equal(2, results.Count);
        Assert.Equal("t1", results[phone].IdentifierToken);
        Assert.Equal("t2", results[tablet].IdentifierToken);
    }

    // ---- MSG-61 --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Push_ResultsAlignedWithTokens()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("first-sent", "second-sent"));
        var zed = new MobileParticipant { DisplayName = "Zed", Token = "token-zed" };
        var amy = new MobileParticipant { DisplayName = "Amy", Token = "token-amy" };

        var results = await Expo(handler).PushNotification(new[] { zed, amy }, Message());

        var sent = JArray.Parse(handler.Requests[0].Body!);
        var firstSentTo = (string)sent[0]["to"]!;
        var secondSentTo = (string)sent[1]["to"]!;
        var byToken = new Dictionary<string, MobileParticipant> { ["token-zed"] = zed, ["token-amy"] = amy };
        Assert.Equal("first-sent", results[byToken[firstSentTo]].IdentifierToken);
        Assert.Equal("second-sent", results[byToken[secondSentTo]].IdentifierToken);
    }

    [Fact]
    public async Task Push_BatchHttpFailure_AllInBatchFailed()
    {
        var handler = new RecordedHttpMessageHandler().Throw(new HttpRequestException("network down")).Respond(HttpStatusCode.OK, Tickets("only-ok"));
        var users = new[]
        {
            new MobileParticipant { DisplayName = "A", Token = "a" }, new MobileParticipant { DisplayName = "B", Token = "b" },
            new MobileParticipant { DisplayName = "C", Token = "c" },
        };

        var results = await Expo(handler, batchSize: 2).PushNotification(users, Message());

        Assert.False(results[users[0]].Succeeded);
        Assert.False(results[users[1]].Succeeded);
        Assert.True(results[users[2]].Succeeded);
        Assert.Equal("only-ok", results[users[2]].IdentifierToken);
    }

    // ---- Expo coverage ---------------------------------------------------------------------------------------------

    [Fact]
    public void Provider_IsExpo() => Assert.Equal("Expo", Expo(new RecordedHttpMessageHandler()).Provider);

    [Fact]
    public async Task Push_PostsTheDocumentedPayload()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("t1"));
        var message = Message();
        message.Priority = MessagePriority.High;

        await Expo(handler).PushNotification(new[] { new MobileParticipant { Token = "device-1" } }, message);

        var request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://push.example.test/send", request.Uri!.ToString());
        var sent = JArray.Parse(request.Body!)[0];
        Assert.Equal("device-1", (string)sent["to"]!);
        Assert.Equal("Title", (string)sent["title"]!);
        Assert.Equal("Body", (string)sent["body"]!);
        Assert.Equal("high", (string)sent["priority"]!);
        Assert.Equal(60, (int)sent["ttl"]!);
    }

    [Fact]
    public async Task Push_BatchesByMaxMessageSendPerRequest()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("1", "2")).Respond(HttpStatusCode.OK, Tickets("3"));
        var users = Enumerable.Range(1, 3).Select(i => new MobileParticipant { DisplayName = $"U{i}", Token = $"t{i}" }).ToArray();

        var results = await Expo(handler, batchSize: 2).PushNotification(users, Message());

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(3, results.Count);
        Assert.All(results.Values, r => Assert.True(r.Succeeded));
    }

    [Fact]
    public async Task Push_ErrorTicket_IsAFailedResultWithRedactedDetail()
    {
        var body = "{\"data\":[{\"status\":\"error\",\"message\":\"device +971501234567 is not registered\",\"details\":{\"error\":\"DeviceNotRegistered\"}}]}";
        var user = new MobileParticipant { Token = "t" };

        var results = await Expo(new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, body)).PushNotification(new[] { user }, Message());

        var failure = results[user];
        Assert.False(failure.Succeeded);
        var error = Assert.IsType<MessageException>(failure.Exception);
        Assert.Equal("DeviceNotRegistered", error.Code);
        Assert.DoesNotContain("971501234567", error.Detail);
    }

    [Fact]
    public async Task Push_RequestLevelErrors_AreFailedResults()
    {
        var body = "{\"errors\":[{\"code\":\"PUSH_TOO_MANY_EXPERIENCE_IDS\",\"message\":\"too many\"}]}";
        var user = new MobileParticipant { Token = "t" };

        var results = await Expo(new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, body)).PushNotification(new[] { user }, Message());

        Assert.False(results[user].Succeeded);
    }

    // ---- NotificationManager -----------------------------------------------------------------------------------------

    private static Mock<INotificationProvider> Provider(Func<MobileParticipant, bool> succeeds)
    {
        var provider = new Mock<INotificationProvider>();
        provider.SetupGet(p => p.Provider).Returns("Expo");
        provider.Setup(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<MobileParticipant> users, NotificationMessage _, CancellationToken _) =>
            {
                // Reference equality: Participant.Equals ignores Token, so two devices of one user are "equal".
                var results = new Dictionary<MobileParticipant, MessageResult>(ReferenceEqualityComparer.Instance);
                foreach (var u in users)
                {
                    results.Add(u, succeeds(u)
                        ? new MessageResult { Succeeded = true }
                        : new MessageResult { Succeeded = false, Exception = new InvalidOperationException("push failed for alice@example.com OTP 482913") });
                }

                return (IDictionary<MobileParticipant, MessageResult>)results;
            });
        return provider;
    }

    private static NotificationManager Manager(Mock<INotificationProvider> provider, IMessageService<NotificationMessage>? service = null) =>
        new(NullLogger<NotificationManager>.Instance, new[] { provider.Object }, service);

    private static NotificationMessage ToDevices(params MobileParticipant[] devices)
    {
        var message = Message();
        foreach (var d in devices) message.Participants.Add(d);
        return message;
    }

    [Fact]
    public async Task Broadcast_AllFail_Throws()
    {
        var manager = Manager(Provider(_ => false));

        var ex = await Assert.ThrowsAsync<MessageException>(() => manager.Broadcast(ToDevices(new MobileParticipant { Token = "t" }), saveMessage: false));

        Assert.Equal("NOTIFICATION_FAILED", ex.Code);
        Assert.DoesNotContain("alice", ex.ToString());
        Assert.DoesNotContain("482913", ex.ToString());
    }

    [Fact]
    public async Task Broadcast_Success_SaveFalse_RecordsNothing()
    {
        var service = new RecordingMessageService<NotificationMessage>();
        var manager = Manager(Provider(_ => true), service);

        Assert.True(await manager.Broadcast(ToDevices(new MobileParticipant { Token = "t" }), saveMessage: false));

        Assert.Empty(service.Events);
    }

    [Fact]
    public async Task Broadcast_SaveTrue_RecordsSent_AndStoresPerDeviceResult()
    {
        var service = new RecordingMessageService<NotificationMessage>();
        var device = new MobileParticipant { Token = "t" };

        Assert.True(await Manager(Provider(_ => true), service).Broadcast(ToDevices(device), saveMessage: true));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, service.Events);
        Assert.True(((MessageResult)device.Properties["NotificationResult"]).Succeeded);
    }

    [Fact]
    public async Task Notify_PartialSuccess_ReturnsTrue()
    {
        var manager = Manager(Provider(u => u.Token == "ok"));

        Assert.True(await manager.Notify(new[] { new MobileParticipant { Token = "ok" }, new MobileParticipant { Token = "bad" } }, "b", "t"));
    }

    [Fact]
    public async Task Notify_AllFail_WithMessageService_RecordsSentThenFail()
    {
        var service = new RecordingMessageService<NotificationMessage>();

        await Assert.ThrowsAsync<MessageException>(() => Manager(Provider(_ => false), service).Notify(new MobileParticipant { Token = "t" }, "b", "t"));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
    }

    [Fact]
    public async Task Notify_NoMatchingProvider_ThrowsNotificationFailed()
    {
        var manager = Manager(Provider(_ => true));

        var ex = await Assert.ThrowsAsync<MessageException>(() =>
            manager.Notify(new MobileParticipant { Token = "t", NotificationProvider = "Unknown" }, "b", "t"));

        Assert.Equal("NOTIFICATION_FAILED", ex.Code);
    }

    [Fact]
    public async Task Notify_NoProviders_ThrowsProvidersNotFound()
    {
        var manager = new NotificationManager(NullLogger<NotificationManager>.Instance, Array.Empty<INotificationProvider>());

        var ex = await Assert.ThrowsAsync<MessageException>(() => manager.Notify(new MobileParticipant { Token = "t" }, "b", "t"));

        Assert.Equal("NOTIFICATION_PROVIDERS_NOT_FOUND", ex.Code);
    }

    [Fact]
    public async Task UpdateMessage_IsNotSupported() =>
        await Assert.ThrowsAsync<NotSupportedException>(() => Manager(Provider(_ => true)).UpdateMessage(Guid.NewGuid(), Message()));

    // ---- Broadcast(string, string): decision B -------------------------------------------------------------------------

    [Fact]
    public void BroadcastString_IsMarkedObsolete_OnTheInterfaceAndTheClass()
    {
        var onInterface = typeof(INotificationMessaging).GetMethods().Single(m => m.Name == "Broadcast" && m.GetParameters()[0].ParameterType == typeof(string));
        var onClass = typeof(NotificationManager).GetMethods().Single(m => m.Name == "Broadcast" && m.GetParameters()[0].ParameterType == typeof(string));

        Assert.NotNull(Attribute.GetCustomAttribute(onInterface, typeof(ObsoleteAttribute)));
        Assert.NotNull(Attribute.GetCustomAttribute(onClass, typeof(ObsoleteAttribute)));
    }

#pragma warning disable CS0618
    [Fact]
    public async Task BroadcastString_HasNoRecipients_ThrowsNoRecipients()
    {
        var ex = await Assert.ThrowsAsync<MessageException>(() => Manager(Provider(_ => true)).Broadcast("body", "title"));

        Assert.Equal("MESSAGING_NO_RECIPIENTS", ex.Code);
    }
#pragma warning restore CS0618
}
