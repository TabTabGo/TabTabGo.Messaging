using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.Text.Twilio;
using TabTabGo.Messaging.TestKit;
using Twilio.Clients;
using Twilio.Http;

namespace TabTabGo.Messaging.Tests;

/// <summary>Code-review round: no raw bodies/numbers in logs, redaction of secrets, failure recorded once with the stack kept.</summary>
public class ReviewRoundTests : OfflineTest
{
    private const string Body = "Your OTP is 482913";
    private const string Number = "+971501234567";

    // ---- (1) Twilio logs -------------------------------------------------------------------------------------------

    private static Mock<ITwilioRestClient> FailedTwilio()
    {
        var client = new Mock<ITwilioRestClient>();
        client.SetupGet(c => c.AccountSid).Returns("ACtestaccount");
        client.Setup(c => c.RequestAsync(It.IsAny<Request>())).ReturnsAsync(new Response(HttpStatusCode.Created,
            $"{{\"sid\":\"SM1\",\"status\":\"failed\",\"to\":\"{Number}\",\"body\":\"{Body}\",\"error_code\":30003,\"error_message\":\"Unreachable destination handset\"}}"));
        return client;
    }

    private static readonly IOptions<TwilioConfiguration> TwilioOptions = Options.Create(new TwilioConfiguration { AccountsId = "ACtestaccount", AuthToken = "x", SenderId = "+10000000000" });

    [Fact]
    public async Task TwilioSms_FailedSend_LogsNeitherBodyNorNumber_ButSidAndCode()
    {
        var log = new CapturingLogger<TwilioSmsMessagingClient>();
        var client = new TwilioSmsMessagingClient(TwilioOptions, log, null!, FailedTwilio().Object);

        await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { Number }, Body));

        Assert.NotEmpty(log.Entries);
        Assert.DoesNotContain("482913", log.Text);
        Assert.DoesNotContain("971501234567", log.Text);
        Assert.Contains("SM1", log.Text);
        Assert.Contains("30003", log.Text);
    }

    [Fact]
    public async Task TwilioWhatsApp_FailedSend_LogsNeitherBodyNorNumber_ButSidAndCode()
    {
        var log = new CapturingLogger<TwilioSmsMessagingClient>();
        var client = new TwilioWhatsAppMessagingClient(TwilioOptions, log, null!, FailedTwilio().Object);

        await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { Number }, Body));

        Assert.NotEmpty(log.Entries);
        Assert.DoesNotContain("482913", log.Text);
        Assert.DoesNotContain("971501234567", log.Text);
        Assert.Contains("SM1", log.Text);
    }

    private sealed class ThrowingTextClient(CapturingLogger<BaseTextMessagingClient> log) : BaseTextMessagingClient(log, new RecordingMessageService<TextMessage>())
    {
        public override Task<MessageResult> SendText(IEnumerable<string> recipients, string body, ContentType contentType = ContentType.Text,
            List<KeyValuePair<string, Stream>>? files = null, string? from = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException($"provider rejected {Number} with body '{Body}'");
    }

    [Fact]
    public async Task BaseText_SendMessage_LogsAProviderFailureRedacted()
    {
        var log = new CapturingLogger<BaseTextMessagingClient>();
        var message = new TextMessage { Body = Body };
        message.Participants.Add(new Recipient { PhoneNumber = Number });

        await Assert.ThrowsAsync<MessageException>(() => new ThrowingTextClient(log).SendMessage(message));

        Assert.NotEmpty(log.Entries);
        Assert.DoesNotContain("482913", log.Text);
        Assert.DoesNotContain("971501234567", log.Text);
        Assert.Contains("InvalidOperationException", log.Text);
    }

    // ---- (4) redaction of secrets ----------------------------------------------------------------------------------

    [Theory]
    [InlineData("Authorization: Bearer abc.DEF-123_xyz== failed", "abc.DEF-123_xyz", "Bearer [secret]")]
    [InlineData("GET https://api.example.test/send?apikey=SECRETVALUE1&x=1 failed", "SECRETVALUE1", "apikey=[secret]")]
    [InlineData("rejected api_key=SECRETVALUE2", "SECRETVALUE2", "api_key=[secret]")]
    [InlineData("login password=hunter22secret failed", "hunter22secret", "password=[secret]")]
    [InlineData("config token: abcdef123456 invalid", "abcdef123456", "token: [secret]")] // gitleaks:allow - synthetic redaction fixture, not a credential
    [InlineData("push to ExponentPushToken[xxxxxxxxxxxxxxxxxxxxxx] failed", "xxxxxxxxxxxxxxxxxxxxxx", "ExponentPushToken[redacted]")]
    [InlineData("key SG.abcdefghijklmnop.qrstuvwxyz0123456789 rejected", "abcdefghijklmnop", "[secret]")]
    public void Redact_MasksSecrets(string input, string secret, string expectedFragment)
    {
        var result = MessageRedaction.Redact(input);

        Assert.DoesNotContain(secret, result);
        Assert.Contains(expectedFragment, result);
    }

    [Theory]
    [InlineData("{\"password\":\"hunter2secret\",\"user\":\"x\"}", "hunter2secret")]
    [InlineData("{\"api_key\": \"SECRETVALUE3\"}", "SECRETVALUE3")]
    [InlineData("'token'='abc123xyz'", "abc123xyz")]
    [InlineData("\"token\" : \"abcdefgh\"", "abcdefgh")]
    [InlineData("password=\"two secret words\" end", "secret words")]
    [InlineData("Authorization: Basic dXNlcjpwYXNzd29yZA== rejected", "dXNlcjpwYXNzd29yZA")]
    [InlineData("{\"access_token\":\"eyJhbGciOi.payload.sig\"}", "eyJhbGciOi")]
    public void Redact_MasksQuotedJsonAndBasicSecrets(string input, string secret) =>
        Assert.DoesNotContain(secret, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_BasicHeader_IsMarked() => Assert.Contains("Basic [secret]", MessageRedaction.Redact("Authorization: Basic dXNlcjpwYXNzd29yZA=="));

    [Fact]
    public async Task TwilioSms_ExceptionDetail_HasSidCodeAndTwilioMessage_ButNeitherBodyNorNumber()
    {
        var client = new TwilioSmsMessagingClient(TwilioOptions, new CapturingLogger<TwilioSmsMessagingClient>(), null!, FailedTwilio().Object);

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { Number }, Body));

        foreach (var text in new[] { ex.Detail, ex.Message, ex.ToString() })
        {
            Assert.DoesNotContain("OTP", text);
            Assert.DoesNotContain("482913", text);
            Assert.DoesNotContain("971501234567", text);
        }

        Assert.Contains("SM1", ex.Detail);
        Assert.Equal("TWILIO_30003", ex.Code);   // the provider code is structured data, not redacted text
        Assert.Contains("Unreachable destination handset", ex.Detail);
    }

    [Fact]
    public async Task TwilioWhatsApp_ExceptionDetail_HasSidCodeAndTwilioMessage_ButNeitherBodyNorNumber()
    {
        var client = new TwilioWhatsAppMessagingClient(TwilioOptions, new CapturingLogger<TwilioSmsMessagingClient>(), null!, FailedTwilio().Object);

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { Number }, Body));

        Assert.DoesNotContain("OTP", ex.Detail);
        Assert.DoesNotContain("971501234567", ex.Detail);
        Assert.Contains("SM1", ex.Detail);
        Assert.Equal("TWILIO_30003", ex.Code);
    }

    [Fact]
    public async Task BaseText_SendMessage_LogsOnlyTheExceptionTypeAndCode_NotTheExceptionObject()
    {
        var log = new CapturingLogger<BaseTextMessagingClient>();
        var message = new TextMessage { Body = Body };
        message.Participants.Add(new Recipient { PhoneNumber = Number });

        await Assert.ThrowsAsync<MessageException>(() => new ThrowingTextClient(log).SendMessage(message));

        Assert.Contains("InvalidOperationException", log.Text);
        Assert.DoesNotContain("   at ", log.Text);
    }

    [Fact]
    public void Redact_LeavesOrdinaryTextAlone() => Assert.Equal("The tokenizer failed at step two", MessageRedaction.Redact("The tokenizer failed at step two"));

    // ---- (5) failure recorded once, stack kept -----------------------------------------------------------------------

    private sealed class EmailClient : BaseEmailMessagingClient
    {
        public Func<MessageResult> Behaviour { get; set; } = () => new MessageResult { Succeeded = true };

        public EmailClient(IMessageService<EmailMessage> service)
            : base(NullLogger<BaseEmailMessagingClient>.Instance, Options.Create(new EmailConfiguration { FromEmail = "f@example.test" }), service)
        {
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc, IEnumerable<MailAddress>? bcc,
            string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files, MessagePriority messagePriority = MessagePriority.Normal,
            CancellationToken cancellationToken = default) => Task.FromResult(Behaviour());
    }

    private static EmailMessage Email()
    {
        var message = new EmailMessage { Subject = "s", Body = "b", Properties = new Dictionary<string, object>() };
        message.Participants.Add(new Sender { Email = "f@example.test" });
        message.Participants.Add(new Recipient { Email = "t@example.test" });
        return message;
    }

    [Fact]
    public async Task SendMessage_ProviderFails_RecordsDraftThenFailExactlyOnce()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new EmailClient(service) { Behaviour = () => new MessageResult { Succeeded = false } };

        await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
    }

    private static MessageResult ProviderBoom() => throw new InvalidOperationException("provider exploded");

    [Fact]
    public async Task SendMessage_ProviderThrows_WrapsWithTheOriginalFrames_AndRecordsFailOnce()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new EmailClient(service) { Behaviour = ProviderBoom };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        // The sanitised inner exception keeps the provider's stack frames (they hold no recipient data).
        Assert.Contains(nameof(ProviderBoom), ex.InnerException!.StackTrace);
        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
    }
}
