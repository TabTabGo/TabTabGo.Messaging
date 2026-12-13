using System.Threading.Tasks;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.SendGrid;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>8.0.1 final round: participant dedup (MSG-31 follow-up), Expo bad responses, SendGrid factory-only DI.</summary>
public class Backport801RoundThreeTests : OfflineTest
{
    private static ExpoNotificationProvider Expo(RecordedHttpMessageHandler handler, int batchSize) => new(
        Options.Create(new ExpoConfiguration { PushUrl = "https://push.example.test/send", MaxMessageSendPerRequest = batchSize }),
        () => new HttpClient(handler, disposeHandler: false));

    private static string Tickets(params string[] ids) =>
        "{\"data\":[" + string.Join(",", ids.Select(i => $"{{\"status\":\"ok\",\"id\":\"{i}\"}}")) + "]}";

    private static MobileParticipant[] Users(int n) =>
        Enumerable.Range(1, n).Select(i => new MobileParticipant { DisplayName = $"U{i}", Token = $"device-{i}" }).ToArray();

    // ---- item 1: SetParticipants keeps two devices of one user -------------------------------------------------

    [Fact]
    public void Recipients_TwoDevicesOfOneUser_AreBothKept()
    {
        var phone = new MobileParticipant { DisplayName = "Sam", Email = "sam@example.test", Token = "phone-1" };
        var tablet = new MobileParticipant { DisplayName = "Sam", Email = "sam@example.test", Token = "tablet-1" };
        var message = new NotificationMessage();

        message.Recipients = new List<Recipient> { phone, tablet };

        Assert.Equal(2, message.Participants.Count);
        Assert.Equal(new[] { "phone-1", "tablet-1" }, message.Participants.Cast<MobileParticipant>().Select(d => d.Token));
    }

    [Fact]
    public void Recipients_SameDeviceTwice_IsStillDeduplicated()
    {
        var message = new NotificationMessage();
        message.Recipients = new List<Recipient> { new MobileParticipant { DisplayName = "Sam", Token = "t" } };

        message.Recipients = new List<Recipient> { new MobileParticipant { DisplayName = "Sam", Token = "t" } };

        Assert.Single(message.Participants);
    }

    [Fact]
    public async Task Broadcast_ToTwoDevicesOfOneUser_PushesToBoth()
    {
        var received = new List<MobileParticipant>();
        var provider = new Mock<INotificationProvider>();
        provider.SetupGet(p => p.Provider).Returns("Expo");
        provider.Setup(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<MobileParticipant> users, NotificationMessage _, CancellationToken _) =>
            {
                received.AddRange(users);
                var map = new Dictionary<MobileParticipant, MessageResult>(ReferenceEqualityComparer.Instance);
                foreach (var u in users) map.Add(u, new MessageResult { Succeeded = true });
                return (IDictionary<MobileParticipant, MessageResult>)map;
            });
        var message = new NotificationMessage { Subject = "t", Body = "b" };
        message.Recipients = new List<Recipient>
        {
            new MobileParticipant { DisplayName = "Sam", Email = "sam@example.test", Token = "phone-1" },
            new MobileParticipant { DisplayName = "Sam", Email = "sam@example.test", Token = "tablet-1" },
        };

        await new NotificationManager(NullLogger<NotificationManager>.Instance, new[] { provider.Object }).Broadcast(message, saveMessage: false);

        Assert.Equal(2, received.Count);
    }

    // ---- item 2: Expo request-level errors and non-JSON bodies --------------------------------------------------

    [Fact]
    public async Task Push_RequestLevelErrorsBody_FailsEveryMessageOfTheBatch_AndKeepsLaterBatchesAligned()
    {
        var handler = new RecordedHttpMessageHandler()
            .Respond(HttpStatusCode.OK, "{\"errors\":[{\"code\":\"PUSH_TOO_MANY_EXPERIENCE_IDS\",\"message\":\"too many for +971501234567\"}]}")
            .Respond(HttpStatusCode.OK, Tickets("third-ok"));
        var users = Users(3);

        var results = await Expo(handler, batchSize: 2).PushNotification(users, new NotificationMessage { Subject = "t", Body = "b" });

        Assert.Equal(3, results.Count);
        Assert.False(results[users[0]].Succeeded);
        Assert.False(results[users[1]].Succeeded);
        Assert.True(results[users[2]].Succeeded);
        Assert.Equal("third-ok", results[users[2]].IdentifierToken);
        Assert.DoesNotContain("971501234567", results[users[0]].Exception!.ToString());
    }

    [Fact]
    public async Task Push_HtmlGatewayBody_FailsTheBatch_WithoutThrowingOutOfTheCall()
    {
        var handler = new RecordedHttpMessageHandler()
            .Respond(HttpStatusCode.OK, Tickets("first-ok", "second-ok"))
            .Respond(HttpStatusCode.BadGateway, "<html><body>502 Bad Gateway</body></html>", "text/html");
        var users = Users(3);

        var results = await Expo(handler, batchSize: 2).PushNotification(users, new NotificationMessage { Subject = "t", Body = "b" });

        Assert.Equal(3, results.Count);
        Assert.True(results[users[0]].Succeeded);
        Assert.True(results[users[1]].Succeeded);
        var failure = results[users[2]];
        Assert.False(failure.Succeeded);
        Assert.IsType<MessageException>(failure.Exception);
        Assert.DoesNotContain("Bad Gateway", failure.Exception!.Message);
        Assert.IsNotType<Newtonsoft.Json.JsonReaderException>(failure.Exception.InnerException);
    }

    [Fact]
    public async Task Push_FewerTicketsThanMessages_FailsTheWholeBatch()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, Tickets("only-one"));
        var users = Users(2);

        var results = await Expo(handler, batchSize: 100).PushNotification(users, new NotificationMessage { Subject = "t", Body = "b" });

        Assert.All(results.Values, r => Assert.False(r.Succeeded));
    }

    // ---- item 4: SendGrid with a factory but without a message service ---------------------------------------------

    [Fact]
    public async Task Di_FactoryOnly_UsesTheNamedHttpClient()
    {
        var handler = new RecordedHttpMessageHandler().RespondFromFixture("sendgrid", "accepted-202");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IOptions<SendGridConfiguration>>(Options.Create(new SendGridConfiguration { ApiKey = "test-key", FromEmail = "from@example.test" }));
        services.AddHttpClient(SendGridEmailMessagingClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        services.AddScoped<SendGridEmailMessagingClient>();
        using var provider = services.BuildServiceProvider();

        var client = provider.CreateScope().ServiceProvider.GetRequiredService<SendGridEmailMessagingClient>();
        var result = await client.SendEmail(new System.Net.Mail.MailAddress("from@example.test"), new[] { new System.Net.Mail.MailAddress("to@example.test") },
            null!, null!, "s", "b", false, null!);

        Assert.True(result.Succeeded);
        Assert.Single(handler.Requests);
    }
}
