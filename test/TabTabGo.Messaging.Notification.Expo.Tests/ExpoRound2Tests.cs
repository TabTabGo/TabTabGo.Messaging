using System.Net;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Notification.Expo.Tests;

/// <summary>Round-2 fixes of the Expo provider: a body that breaks or has an unexpected shape fails its batch only; provider codes are sanitised.</summary>
public class ExpoRound2Tests : OfflineTest
{
    private sealed class BrokenBody(Exception error) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.FromException(error);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static ExpoNotificationProvider Expo(RecordedHttpMessageHandler handler)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        return new ExpoNotificationProvider(Options.Create(new ExpoConfiguration { PushUrl = "https://push.example.test/send", MaxMessageSendPerRequest = 100 }), factory.Object);
    }

    private static string Tickets(int count) => "{\"data\":[" + string.Join(",", Enumerable.Range(0, count).Select(i => $"{{\"status\":\"ok\",\"id\":\"t{i}\"}}")) + "]}";

    private static List<MobileParticipant> Devices(int count) =>
        Enumerable.Range(0, count).Select(i => new MobileParticipant { DisplayName = "U" + i, Token = "token-" + i }).ToList();

    private static HttpResponseMessage Broken(Exception error) => new(HttpStatusCode.OK) { Content = new BrokenBody(error) };

    public static IEnumerable<object[]> SecondBatchFailures() => new[]
    {
        new object[] { "io", (Func<HttpResponseMessage>)(() => Broken(new IOException("connection reset"))) },
        new object[] { "http", (Func<HttpResponseMessage>)(() => Broken(new HttpRequestException("broken"))) },
        new object[] { "data element is not an object", (Func<HttpResponseMessage>)(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":[1,2,3]}") }) },
        new object[] { "data is an object", (Func<HttpResponseMessage>)(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":{\"status\":\"ok\"}}") }) },
        new object[] { "not json", (Func<HttpResponseMessage>)(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>bad gateway</html>") }) },
    };

    [Theory]
    [MemberData(nameof(SecondBatchFailures))]
    public async Task PushNotification_250Devices_BatchTwoBreaks_KeepsBatchOneAndThreeResults(string shape, Func<HttpResponseMessage> second)
    {
        var handler = new RecordedHttpMessageHandler()
            .Respond(HttpStatusCode.OK, Tickets(100))
            .Respond(second())
            .Respond(HttpStatusCode.OK, Tickets(50));
        var devices = Devices(250);

        var results = await Expo(handler).PushNotification(devices, new NotificationMessage { Subject = "s", Body = "b" });

        Assert.True(results.Count == 250, shape);
        Assert.All(devices.Take(100), d => Assert.True(results[d].Succeeded, shape));
        Assert.All(devices.Skip(100).Take(100), d => Assert.False(results[d].Succeeded, shape));
        Assert.All(devices.Skip(200), d => Assert.True(results[d].Succeeded, shape));
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task PushNotification_BodyBreaksMidRead_CodeIsRequestFailed()
    {
        var handler = new RecordedHttpMessageHandler().Respond(Broken(new IOException("reset")));
        var device = Devices(1)[0];

        var results = await Expo(handler).PushNotification(new[] { device }, new NotificationMessage { Subject = "s", Body = "b" });

        Assert.Equal("EXPO_REQUEST_FAILED", results[device].ErrorCode);
    }

    [Fact]
    public async Task PushNotification_CallerCancels_StillThrows()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets(1));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Expo(handler).PushNotification(Devices(1), new NotificationMessage { Subject = "s", Body = "b" }, cts.Token));
    }

    [Theory]
    [InlineData("DeviceNotRegistered", "DeviceNotRegistered")]
    [InlineData("call +971501234567 now", "EXPO_ERROR")]
    [InlineData("password=hunter2", "EXPO_ERROR")]
    [InlineData("ExponentPushToken[abcdefgh]", "EXPO_ERROR")]
    [InlineData("bad code with spaces", "EXPO_ERROR")]
    public async Task PushNotification_ProviderCode_IsSanitised(string code, string expected)
    {
        var body = "{\"data\":[{\"status\":\"error\",\"message\":\"x\",\"details\":{\"error\":\"" + code + "\"}}]}";
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, body);
        var device = Devices(1)[0];

        var results = await Expo(handler).PushNotification(new[] { device }, new NotificationMessage { Subject = "s", Body = "b" });

        Assert.Equal(expected, results[device].ErrorCode);
        Assert.Equal(expected, ((TabTabGo.Messaging.Exceptions.MessageException)results[device].Exception!).ErrorCode);
    }
}
