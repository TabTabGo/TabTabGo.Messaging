using System.Net;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Round 2: a broken or oddly shaped Expo body fails its batch only, and provider codes are sanitised.</summary>
public class Round2ExpoTests : OfflineTest
{
    private sealed class BrokenBody : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.FromException(new IOException("reset"));

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static ExpoNotificationProvider Expo(RecordedHttpMessageHandler handler) => new(
        Options.Create(new ExpoConfiguration { PushUrl = "https://push.example.test/send", MaxMessageSendPerRequest = 100 }),
        () => new HttpClient(handler, disposeHandler: false));

    private static string Tickets(int n) =>
        "{\"data\":[" + string.Join(",", Enumerable.Range(0, n).Select(i => $"{{\"status\":\"ok\",\"id\":\"t{i}\"}}")) + "]}";

    private static MobileParticipant[] Users(int n) =>
        Enumerable.Range(0, n).Select(i => new MobileParticipant { DisplayName = "U" + i.ToString("D4"), Token = "device-" + i }).ToArray(); // 8.0.x orders by display name: zero-padded

    [Theory]
    [InlineData("io")]
    [InlineData("data element is not an object")]
    public async Task Push_250Devices_BatchTwoBreaks_KeepsTheOtherBatches(string shape)
    {
        var second = shape == "io"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new BrokenBody() }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":[1,2,3]}") };
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets(100)).Respond(second).Respond(HttpStatusCode.OK, Tickets(50));
        var users = Users(250);

        var results = await Expo(handler).PushNotification(users, new NotificationMessage { Subject = "s", Body = "b" });

        Assert.Equal(250, results.Count);
        Assert.All(users.Take(100), u => Assert.True(results[u].Succeeded));
        Assert.All(users.Skip(100).Take(100), u => Assert.False(results[u].Succeeded));
        Assert.All(users.Skip(200), u => Assert.True(results[u].Succeeded));
    }

    [Theory]
    [InlineData("DeviceNotRegistered", "DeviceNotRegistered")]
    [InlineData("call +971501234567 now", "EXPO_ERROR")]
    [InlineData("password=hunter2", "EXPO_ERROR")]
    public async Task Push_ProviderCode_IsSanitised(string code, string expected)
    {
        var body = "{\"data\":[{\"status\":\"error\",\"message\":\"x\",\"details\":{\"error\":\"" + code + "\"}}]}";
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, body);
        var users = Users(1);

        var results = await Expo(handler).PushNotification(users, new NotificationMessage { Subject = "s", Body = "b" });

        Assert.Equal(expected, ((MessageException)results[users[0]].Exception!).Code);
    }

    private sealed class HangUntilCancelled : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Push_PassesTheCancellationTokenToThePost()
    {
        var provider = new ExpoNotificationProvider(
            Options.Create(new ExpoConfiguration { PushUrl = "https://push.example.test/send", MaxMessageSendPerRequest = 100 }),
            () => new HttpClient(new HangUntilCancelled(), disposeHandler: false));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var push = provider.PushNotification(Users(1), new NotificationMessage { Subject = "s", Body = "b" }, cts.Token);
        var finished = await Task.WhenAny(push, Task.Delay(TimeSpan.FromSeconds(20)));

        Assert.Same(push, finished); // without the token the post would wait for the HttpClient timeout
        var results = await push;
        Assert.All(results.Values, r => Assert.False(r.Succeeded));
    }
}
