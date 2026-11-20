using System.Net;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Notification.Expo.Tests;

/// <summary>Expo payload and result handling (MSG-62..65, MSG-61 order, B10-12).</summary>
public class ExpoV10Tests : OfflineTest
{
    private static ExpoNotificationProvider Expo(RecordedHttpMessageHandler handler, ExpoConfiguration? config = null, Mock<IHttpClientFactory>? factory = null)
    {
        config ??= new ExpoConfiguration { PushUrl = "https://push.example.test/send" };
        factory ??= new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        return new ExpoNotificationProvider(Options.Create(config), factory.Object);
    }

    private static string Tickets(params string[] ids) => "{\"data\":[" + string.Join(",", ids.Select(i => $"{{\"status\":\"ok\",\"id\":\"{i}\"}}")) + "]}";

    private static MobileParticipant Device(string token = "token-1", string name = "User") => new() { DisplayName = name, Token = token };

    private static async Task<JObject> Payload(NotificationMessage message, ExpoConfiguration? config = null)
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("t"));
        await Expo(handler, config ?? new ExpoConfiguration { PushUrl = "https://push.example.test/send" }).PushNotification(new[] { Device() }, message);
        return (JObject)JArray.Parse(handler.Requests[0].Body!)[0];
    }

    [Fact]
    public async Task Push_UsesNamedHttpClient()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("t"));
        var factory = new Mock<IHttpClientFactory>();

        await Expo(handler, factory: factory).PushNotification(new[] { Device() }, new NotificationMessage { Subject = "t", Body = "b" });

        factory.Verify(f => f.CreateClient("TabTabGo.Messaging.Notification.Expo"), Times.Once);
    }

    [Fact]
    public async Task Push_DoesNotMutateMessageProperties()
    {
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        foreach (var key in new[] { "category", "subtitle", "sound", "badge", "channelId", "expiration", "ttl", "custom" }) message.ExtraProperties[key] = key == "badge" || key == "ttl" || key == "expiration" ? 5 : key;

        await Payload(message);

        Assert.Equal(8, message.ExtraProperties.Count);
    }

    [Fact]
    public async Task Push_Expiration_Sent()
    {
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        message.ExtraProperties["expiration"] = 1900000000;

        var payload = await Payload(message);

        Assert.Equal(1900000000, (long)payload["expiration"]!);
        Assert.Null(payload["ttl"]);
    }

    [Fact]
    public async Task Push_Ttl_OverridesDefault()
    {
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        message.ExtraProperties["ttl"] = 30;

        Assert.Equal(30, (int)(await Payload(message))["ttl"]!);
    }

    [Fact]
    public async Task Push_NoTtlNoExpiration_UsesTheConfiguredDefaults()
    {
        var payload = await Payload(new NotificationMessage { Subject = "t", Body = "b" }, new ExpoConfiguration { PushUrl = "https://push.example.test/send", DefaultTtl = 60, DefaultExpiration = 1800000000 });

        Assert.Equal(60, (int)payload["ttl"]!);
        Assert.Equal(1800000000, (long)payload["expiration"]!);
    }

    [Theory]
    [InlineData(MessagePriority.Low, "normal")]
    [InlineData(MessagePriority.Normal, "default")]
    [InlineData(MessagePriority.High, "high")]
    public async Task Push_PriorityMapsToExpoValues(MessagePriority priority, string expected) =>
        Assert.Equal(expected, (string)(await Payload(new NotificationMessage { Subject = "t", Body = "b", Priority = priority }))["priority"]!);

    [Fact]
    public async Task Push_Badge_Numeric()
    {
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        message.ExtraProperties["badge"] = "7";

        var badge = (await Payload(message))["badge"]!;

        Assert.Equal(JTokenType.Integer, badge.Type);
        Assert.Equal(7, (int)badge);
    }

    [Fact]
    public async Task Push_BadgeNotANumber_IsOmitted()
    {
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        message.ExtraProperties["badge"] = "many";

        Assert.Null((await Payload(message))["badge"]);
    }

    [Fact]
    public async Task Push_TtlParsedInvariant_UnderAnyCulture()
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
        try
        {
            var message = new NotificationMessage { Subject = "t", Body = "b" };
            message.ExtraProperties["ttl"] = "45";

            Assert.Equal(45, (int)(await Payload(message))["ttl"]!);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public async Task Push_Http500Html_FailedResults()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.InternalServerError, "<html>Bad gateway</html>", "text/html");
        var users = new[] { Device("a"), Device("b") };

        var results = await Expo(handler).PushNotification(users, new NotificationMessage { Subject = "t", Body = "b" });

        Assert.All(results.Values, r => Assert.False(r.Succeeded));
        Assert.Equal(2, results.Count);
    }

    [Fact]
    public async Task Push_NonSuccessStatus_WithAJsonBody_IsStillFailed()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.TooManyRequests, Tickets("looks-ok"));

        var results = await Expo(handler).PushNotification(new[] { Device() }, new NotificationMessage { Subject = "t", Body = "b" });

        Assert.False(results.Values.Single().Succeeded);
    }

    [Fact]
    public async Task Push_TokenPassed_Cancels()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("t"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Expo(handler).PushNotification(new[] { Device() }, new NotificationMessage { Subject = "t", Body = "b" }, cts.Token));
    }

    [Fact]
    public async Task Push_ErrorTicketWithoutMessageOrDetails_NoNullReference()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, "{\"data\":[{\"status\":\"error\"}]}");

        var results = await Expo(handler).PushNotification(new[] { Device() }, new NotificationMessage { Subject = "t", Body = "b" });

        Assert.False(results.Values.Single().Succeeded);
    }

    [Fact]
    public async Task Push_ErrorsWithoutCodeOrMessage_NoNullReference()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, "{\"errors\":[{}]}");

        var results = await Expo(handler).PushNotification(new[] { Device() }, new NotificationMessage { Subject = "t", Body = "b" });

        Assert.False(results.Values.Single().Succeeded);
    }

    [Fact]
    public async Task Push_KeepsTheCallersOrder_NotDisplayNameOrder()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("first", "second"));
        var zed = Device("token-zed", "Zed");
        var amy = Device("token-amy", "Amy");

        var results = await Expo(handler).PushNotification(new[] { zed, amy }, new NotificationMessage { Subject = "t", Body = "b" });

        Assert.Equal("token-zed", (string)JArray.Parse(handler.Requests[0].Body!)[0]["to"]!);
        Assert.Equal("first", results[zed].IdentifierToken);
        Assert.Equal("second", results[amy].IdentifierToken);
    }

    [Fact]
    public void Constructor_ExistingOneArgumentShape_StillWorks() =>
        Assert.Equal("Expo", new ExpoNotificationProvider(Options.Create(new ExpoConfiguration())).Provider);

    [Fact]
    public void ExpoConfiguration_Defaults()
    {
        var config = new ExpoConfiguration();

        Assert.Equal("https://exp.host/--/api/v2/push/send", config.PushUrl);
        Assert.Equal(60, config.DefaultTtl);
        Assert.Null(config.DefaultExpiration);
        Assert.Equal(100, config.MaxMessageSendPerRequest);
    }
}
