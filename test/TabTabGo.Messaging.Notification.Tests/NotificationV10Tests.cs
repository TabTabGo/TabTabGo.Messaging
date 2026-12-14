using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Notification.Tests;

/// <summary>NotificationManager v10 contract (ADR 0005, MSG-53..59, B10-5, B10-7).</summary>
public class NotificationV10Tests : OfflineTest
{
    private static IDictionary<MobileParticipant, MessageResult> Dict(IList<MobileParticipant> users, Func<MobileParticipant, int, bool> succeeded)
    {
        var results = new Dictionary<MobileParticipant, MessageResult>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < users.Count; i++) results[users[i]] = new MessageResult { Succeeded = succeeded(users[i], i), IdentifierToken = "id" };
        return results;
    }

    private sealed class Rig
    {
        public Mock<INotificationProvider> Provider { get; } = new();
        public List<NotificationMessage> Seen { get; } = new();
        public List<IReadOnlyList<MobileParticipant>> Devices { get; } = new();
        public bool Succeed { get; set; } = true;

        public Rig(string name = "Expo")
        {
            Provider.SetupGet(p => p.Provider).Returns(name);
            Provider.Setup(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IEnumerable<MobileParticipant> users, NotificationMessage message, CancellationToken _) =>
                {
                    Seen.Add(message);
                    var list = users.ToList();
                    Devices.Add(list);
                    return Dict(list, (_, _) => Succeed);
                });
        }

        public NotificationManager Manager(IMessageService<NotificationMessage>? service = null) =>
            new(NullLogger<NotificationManager>.Instance, new[] { Provider.Object }, service);
    }

    private static MobileParticipant Device(string token = "t1", string provider = "Expo") =>
        new() { DisplayName = "User", Token = token, NotificationProvider = provider };

    [Fact]
    public async Task Notify_ListOverload_SetsSubjectToTitle()
    {
        var rig = new Rig();

        await rig.Manager().Notify(new[] { Device() }, "body", "the title", save: false);

        Assert.Equal("the title", Assert.Single(rig.Seen).Subject);
    }

    [Fact]
    public async Task Notify_SingleOverload_SetsSubjectToTitle()
    {
        var rig = new Rig();

        await rig.Manager().Notify(Device(), "body", "the title", save: false);

        Assert.Equal("the title", Assert.Single(rig.Seen).Subject);
    }

    [Fact]
    public async Task Notify_DataIsCopied_NotAliased()
    {
        var rig = new Rig();
        var data = new Dictionary<string, object> { ["k"] = "v" };

        await rig.Manager().Notify(Device(), "b", "t", data: data, save: false);
        rig.Seen[0].ExtraProperties["added"] = 1;

        Assert.Single(data);
    }

    [Fact]
    public async Task SendMessage_PlainRecipient_Skipped()
    {
        var rig = new Rig();
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        message.AddRecipient(new Recipient { Email = "plain@example.test" });
        message.AddRecipient(Device("t1"));

        Assert.True(await rig.Manager().SendMessage(message));

        Assert.Equal("t1", Assert.Single(Assert.Single(rig.Devices)).Token);
    }

    [Fact]
    public async Task SendMessage_OnlyPlainRecipients_NoRecipients()
    {
        var rig = new Rig();
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        message.AddRecipient(new Recipient { Email = "plain@example.test" });

        var ex = await Assert.ThrowsAsync<MessageException>(() => rig.Manager().SendMessage(message));

        Assert.Equal("MESSAGING_NO_RECIPIENTS", ex.Code);
        Assert.Equal(400, (int)ex.HttpStatusCode);
    }

    [Fact]
    public async Task Provider_Match_TurkishCulture()
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
        try
        {
            var rig = new Rig("MAIL");

            Assert.True(await rig.Manager().Notify(Device(provider: "mail"), "b", "t", save: false));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public async Task SendMessage_StatusOrder_DraftThenSent()
    {
        var rig = new Rig();
        var service = new RecordingMessageService<NotificationMessage>();

        await rig.Manager(service).Notify(Device(), "b", "t");

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, service.Events);
    }

    [Fact]
    public async Task SendMessage_AllFail_DraftThenFail_AndMessageHasCount()
    {
        var rig = new Rig { Succeed = false };
        var service = new RecordingMessageService<NotificationMessage>();

        var ex = await Assert.ThrowsAsync<MessageException>(() => rig.Manager(service).Notify(new[] { Device("a"), Device("b") }, "b", "t"));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
        Assert.Equal("NOTIFICATION_FAILED", ex.Code);
        Assert.Equal(502, (int)ex.HttpStatusCode);
        Assert.Contains("2 devices", ex.Detail);
    }

    [Fact]
    public async Task SendMessage_PartialSuccess_RecordsSent()
    {
        var rig = new Rig();
        rig.Provider.Setup(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<MobileParticipant> users, NotificationMessage _, CancellationToken _) =>
                Dict(users.ToList(), (_, i) => i == 0));
        var service = new RecordingMessageService<NotificationMessage>();

        Assert.True(await rig.Manager(service).Notify(new[] { Device("a"), Device("b") }, "b", "t"));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, service.Events);
    }

    [Fact]
    public async Task SendMessage_PerDeviceResult_StoredOnTheParticipant()
    {
        var rig = new Rig();
        var device = Device();

        await rig.Manager(new RecordingMessageService<NotificationMessage>()).Notify(device, "b", "t");

        Assert.IsType<MessageResult>(device.ExtraProperties["NotificationResult"]);
    }

    [Fact]
    public async Task SendMessage_NoProviderResult_ThrowsNotificationFailed_WithADistinctDetail()
    {
        var rig = new Rig("Other");

        var ex = await Assert.ThrowsAsync<MessageException>(() => rig.Manager().Notify(Device(provider: "Expo"), "b", "t", save: false));

        Assert.Equal("NOTIFICATION_FAILED", ex.Code);
        Assert.Contains("No notification provider handles", ex.Detail);
    }

    [Fact]
    public async Task SendMessage_NoProviders_ProvidersNotFound503()
    {
        var manager = new NotificationManager(NullLogger<NotificationManager>.Instance, Array.Empty<INotificationProvider>());

        var ex = await Assert.ThrowsAsync<MessageException>(() => manager.Notify(Device(), "b", "t"));

        Assert.Equal("NOTIFICATION_PROVIDERS_NOT_FOUND", ex.Code);
        Assert.Equal(503, (int)ex.HttpStatusCode);
    }

    [Fact]
    public async Task Broadcast_Sends_AndSaveFalseRecordsNothing()
    {
        var rig = new Rig();
        var service = new RecordingMessageService<NotificationMessage>();
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        message.AddRecipient(Device());

        Assert.True(await rig.Manager(service).Broadcast(message, saveMessage: false));

        Assert.Empty(service.Events);
        Assert.Single(rig.Seen);
    }

    [Fact]
    public async Task UpdateMessage_NotSupported()
    {
        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => new Rig().Manager().UpdateMessage(Guid.NewGuid(), new NotificationMessage()));

        Assert.Contains("cannot be edited", ex.Message);
    }

    [Fact]
    public async Task BroadcastString_StillThrowsNoRecipients()
    {
#pragma warning disable CS0618
        var ex = await Assert.ThrowsAsync<MessageException>(() => new Rig().Manager().Broadcast("body", "title"));
#pragma warning restore CS0618
        Assert.Equal("MESSAGING_NO_RECIPIENTS", ex.Code);
    }
}
