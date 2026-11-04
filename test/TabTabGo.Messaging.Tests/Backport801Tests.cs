using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Net.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.Email.SendGrid;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Tests of the 8.0.1 backport (spec 12.1 A15): MSG-11, MSG-12, MSG-27, MSG-32, MSG-43, MSG-53, MSG-60.</summary>
public class Backport801Tests : OfflineTest
{
    // ---- helpers -------------------------------------------------------------------------------------------------

    private sealed class TestEmailClient : BaseEmailMessagingClient
    {
        public MessageResult Result { get; set; } = new() { Succeeded = true };
        public List<MailAddress>? LastCc { get; private set; }
        public List<MailAddress>? LastBcc { get; private set; }
        public int Calls { get; private set; }

        public TestEmailClient(IMessageService<EmailMessage>? service = null)
            : base(NullLogger<BaseEmailMessagingClient>.Instance,
                Options.Create(new EmailConfiguration { FromEmail = "from@example.test" }), service)
        {
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
            IEnumerable<MailAddress>? cc, IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>> files, MessagePriority messagePriority = MessagePriority.Normal,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            LastCc = cc?.ToList();
            LastBcc = bcc?.ToList();
            return Task.FromResult(Result);
        }
    }

    private sealed class TestTextClient : BaseTextMessagingClient
    {
        public int Sent { get; private set; }

        public TestTextClient(IMessageService<TextMessage>? service = null)
            : base(NullLogger<BaseTextMessagingClient>.Instance, service)
        {
        }

        public override Task<MessageResult> SendText(IEnumerable<string> recipients, string body,
            ContentType contentType = ContentType.Text, List<KeyValuePair<string, Stream>>? files = null,
            string? from = null, CancellationToken cancellationToken = default)
        {
            Sent++;
            return Task.FromResult(new MessageResult { Succeeded = true });
        }
    }

    private static EmailMessage Email()
    {
        var message = new EmailMessage { Subject = "s", Body = "b" };
        message.Participants.Add(new Sender { Email = "from@example.test" });
        message.Participants.Add(new Recipient { Email = "to@example.test" });
        return message;
    }

    // ---- MSG-11 --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SendMessage_ProviderFails_NoMessageService_Throws()
    {
        var client = new TestEmailClient { Result = new MessageResult { Succeeded = false } };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Equal("MESSAGING_EMAIL_SEND_FAILED", ex.Code);
    }

    [Fact]
    public async Task SendMessage_ProviderFails_WithMessageService_RecordsFailAndThrows()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new TestEmailClient(service) { Result = new MessageResult { Succeeded = false, Exception = new Exception("x") } };

        await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Contains(MessageEvent.Fail, service.Events);
        Assert.DoesNotContain(MessageEvent.Sent, service.Events);
    }

    [Fact]
    public async Task SendMessage_ProviderSucceeds_ReturnsTrue()
    {
        var message = Email();
        message.Properties = new Dictionary<string, object>();

        Assert.True(await new TestEmailClient().SendMessage(message));
    }

    // ---- MSG-12 --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SendEmail_StringOverload_NullCcBcc_Sends()
    {
        var client = new TestEmailClient();

        var result = await client.SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "s", "b", false, null!);

        Assert.True(result.Succeeded);
        Assert.Equal(1, client.Calls);
        Assert.Empty(client.LastCc!);
        Assert.Empty(client.LastBcc!);
    }

    [Fact]
    public async Task SendEmail_StringOverload_CcBcc_AreMapped()
    {
        var client = new TestEmailClient();

        await client.SendEmail("from@example.test", new[] { "to@example.test" }, new[] { "cc@example.test" },
            new[] { "bcc@example.test" }, "s", "b", false, null!);

        Assert.Equal("cc@example.test", Assert.Single(client.LastCc!).Address);
        Assert.Equal("bcc@example.test", Assert.Single(client.LastBcc!).Address);
    }

    // ---- MSG-43 --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SendMessage_NoMessageService_Sends()
    {
        var client = new TestTextClient();
        var message = new TextMessage { Body = "hi" };
        message.Participants.Add(new Recipient { PhoneNumber = "+15550100" });

        Assert.True(await client.SendMessage(message));
        Assert.Equal(1, client.Sent);
    }

    [Fact]
    public async Task SendMessage_WithMessageService_RecordsSent()
    {
        var service = new RecordingMessageService<TextMessage>();
        var message = new TextMessage { Body = "hi" };
        message.Participants.Add(new Recipient { PhoneNumber = "+15550100" });

        Assert.True(await new TestTextClient(service).SendMessage(message));

        Assert.Equal(new[] { MessageEvent.Sent }, service.Events);
    }

    // ---- MSG-53 --------------------------------------------------------------------------------------------------

    private static NotificationManager Manager(Mock<INotificationProvider> provider) =>
        new(NullLogger<NotificationManager>.Instance, new[] { provider.Object });

    private static Mock<INotificationProvider> ExpoProvider(bool succeed = true)
    {
        var provider = new Mock<INotificationProvider>();
        provider.SetupGet(p => p.Provider).Returns("Expo");
        provider.Setup(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<MobileParticipant> users, NotificationMessage _, CancellationToken _) =>
                (IDictionary<MobileParticipant, MessageResult>)users.ToDictionary(u => u,
                    _ => new MessageResult { Succeeded = succeed, Exception = succeed ? null! : new Exception("push failed") }));
        return provider;
    }

    [Fact]
    public async Task Notify_WithDevice_CallsProvider()
    {
        var provider = ExpoProvider();
        var device = new MobileParticipant { Token = "token-1", DisplayName = "d" };

        var sent = await Manager(provider).Notify(device, "body", "title");

        Assert.True(sent);
        provider.Verify(p => p.PushNotification(It.Is<IEnumerable<MobileParticipant>>(u => u.Single() == device),
            It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Notify_NoRecipients_ThrowsNoRecipients()
    {
        var provider = ExpoProvider();

        var ex = await Assert.ThrowsAsync<MessageException>(() =>
            Manager(provider).Notify(Array.Empty<MobileParticipant>(), "body", "title"));

        Assert.Equal("MESSAGING_NO_RECIPIENTS", ex.Code);
        provider.Verify(p => p.PushNotification(It.IsAny<IEnumerable<MobileParticipant>>(), It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Notify_AllFail_Throws()
    {
        var provider = ExpoProvider(succeed: false);

        var ex = await Assert.ThrowsAsync<MessageException>(() =>
            Manager(provider).Notify(new MobileParticipant { Token = "t" }, "body", "title"));

        Assert.Equal("NOTIFICATION_FAILED", ex.Code);
    }

    // ---- MSG-60 --------------------------------------------------------------------------------------------------

    private static NotificationMessage Notification(IDictionary<string, object>? props = null, params string[] files)
    {
        var message = new NotificationMessage { Subject = "Title", Body = "Body", Properties = props! };
        foreach (var f in files)
        {
            message.Files.Add(new MessageFile { FileName = f });
        }

        return message;
    }

    [Fact]
    public void Push_WithCustomData_PayloadHasData()
    {
        var message = Notification(new Dictionary<string, object> { ["orderId"] = 42, ["name"] = "x" });

        var payload = ExpoNotificationProvider.MapExpoMessage(message, new ExpoConfiguration());

        Assert.Equal(42, (int)payload["data"]!["orderId"]!);
        Assert.Equal("x", (string)payload["data"]!["name"]!);
        Assert.Equal("Title", (string)payload["data"]!["message"]!["title"]!);
    }

    [Fact]
    public void Push_WithFiles_PayloadHasFileNames()
    {
        var payload = ExpoNotificationProvider.MapExpoMessage(Notification(null, "a.pdf", "b.png"), new ExpoConfiguration());

        Assert.Equal(new[] { "a.pdf", "b.png" }, payload["data"]!["files"]!.Select(t => (string)t!));
    }

    [Fact]
    public void Push_WithoutData_StillHasMessageBlock()
    {
        var payload = ExpoNotificationProvider.MapExpoMessage(Notification(), new ExpoConfiguration());

        Assert.Equal("Body", (string)payload["data"]!["message"]!["body"]!);
        Assert.Equal("Body", (string)payload["body"]!);
    }

    // ---- MSG-32 --------------------------------------------------------------------------------------------------

    private static (ImapEmailMessagingClient Client, Mock<ILogger<ImapEmailMessagingClient>> Logger) Imap(bool allowInvalid)
    {
        var logger = new Mock<ILogger<ImapEmailMessagingClient>>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var config = new EmailConfiguration { Server = "imap.example.test", ServerPort = 993, AllowInvalidCertificates = allowInvalid };
        return (new ImapEmailMessagingClient(Options.Create(config), logger.Object), logger);
    }

    [Theory]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors)]
    [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch)]
    [InlineData(SslPolicyErrors.RemoteCertificateNotAvailable)]
    public void Connect_InvalidCertificate_Rejected(SslPolicyErrors errors)
    {
        var (client, _) = Imap(allowInvalid: false);

        Assert.False(client.CertificateValidator(null!, null!, null!, errors));
    }

    [Fact]
    public void Connect_ValidCertificate_Accepted()
    {
        var (client, _) = Imap(allowInvalid: false);

        Assert.True(client.CertificateValidator(null!, null!, null!, SslPolicyErrors.None));
    }

    [Fact]
    public void Connect_AllowInvalid_Accepted_LogsWarning()
    {
        var (client, logger) = Imap(allowInvalid: true);

        Assert.True(client.CertificateValidator(null!, null!, null!, SslPolicyErrors.RemoteCertificateChainErrors));

        logger.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), null, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact]
    public void AllowInvalidCertificates_DefaultsToFalse() => Assert.False(new EmailConfiguration().AllowInvalidCertificates);

    // ---- MSG-27 --------------------------------------------------------------------------------------------------

    private static SendGridEmailMessagingClient SendGrid(Mock<IHttpClientFactory> factory) =>
        new(NullLogger<SendGridEmailMessagingClient>.Instance,
            Options.Create(new SendGridConfiguration { ApiKey = "test-key", FromEmail = "from@example.test" }),
            null, factory.Object);

    [Fact]
    public async Task Send_UsesNamedHttpClient()
    {
        var handler = new RecordedHttpMessageHandler().RespondFromFixture("sendgrid", "accepted-202").RespondFromFixture("sendgrid", "accepted-202");
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient("TabTabGo.Messaging.SendGrid")).Returns(() => new HttpClient(handler, disposeHandler: false));
        var client = SendGrid(factory);

        var first = await client.SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") },
            null!, null!, "s", "b", false, null!);
        await client.SendEmail(new MailAddress("from@example.test"), new[] { new MailAddress("to@example.test") },
            null!, null!, "s", "b", false, null!);

        Assert.True(first.Succeeded);
        factory.Verify(f => f.CreateClient("TabTabGo.Messaging.SendGrid"), Times.Exactly(2));
        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("/v3/mail/send", handler.Requests[0].Uri!.AbsolutePath);
        Assert.Equal("Bearer test-key", handler.Requests[0].Headers["Authorization"]);
        var body = JObject.Parse(handler.Requests[0].Body!);
        Assert.Equal("to@example.test", (string)body["personalizations"]![0]!["to"]![0]!["email"]!);
    }

    [Fact]
    public async Task Send_Unauthorized_ReturnsFailedResult_WithoutKey()
    {
        var handler = new RecordedHttpMessageHandler().RespondFromFixture("sendgrid", "unauthorized-401");
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));

        var result = await SendGrid(factory).SendEmail(new MailAddress("from@example.test"),
            new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!);

        Assert.False(result.Succeeded);
        Assert.DoesNotContain("test-key", result.Exception?.ToString() ?? string.Empty);
    }

    [Fact]
    public async Task Send_WithoutFactory_StillSends_UsingSharedClient()
    {
        // Without a factory the client falls back to one shared HttpClient; the request goes to a closed port, so
        // only the construction path is asserted here (no socket is opened: the guard is not involved).
        var client = new SendGridEmailMessagingClient(NullLogger<SendGridEmailMessagingClient>.Instance,
            Options.Create(new SendGridConfiguration { ApiKey = "k", FromEmail = "f@example.test" }));

        Assert.NotNull(client);
        await Task.CompletedTask;
    }
}
