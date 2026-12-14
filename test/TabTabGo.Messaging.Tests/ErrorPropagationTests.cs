using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

public class ErrorPropagationTests : OfflineTest
{
    private sealed class FailingEmailClient(MessageResult result, IMessageService<EmailMessage> service)
        : BaseEmailMessagingClient(NullLogger<BaseEmailMessagingClient>.Instance,
            Options.Create(new EmailConfiguration { FromEmail = "from@example.test" }), service)
    {
        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to,
            IEnumerable<MailAddress> cc, IEnumerable<MailAddress> bcc, string subject, string body, bool isBodyHtml,
            List<KeyValuePair<string, Stream>>? files, Enums.MessagePriority messagePriority = Enums.MessagePriority.Normal,
            CancellationToken cancellationToken = default) => Task.FromResult(result);
    }

    private static EmailMessage Email()
    {
        var message = new EmailMessage { Subject = "s", Body = "b" };
        message.Participants.Add(new Sender { Email = "from@example.test" });
        message.Participants.Add(new Recipient { Email = "to@example.test" });
        return message;
    }

    [Fact]
    public async Task SendMessage_ProviderFails_KeepsProviderExceptionAsInner_AndItsDetail()
    {
        var providerError = new MessageException("rejected recipient +971501234567", "PROVIDER");
        var client = new FailingEmailClient(new MessageResult { Succeeded = false, Exception = providerError },
            new RecordingMessageService<EmailMessage>());

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Same(providerError, ex.InnerException);
        Assert.Equal(providerError.Detail, ex.Detail);
        Assert.DoesNotContain("971501234567", ex.Message);
    }

    [Fact]
    public async Task SendMessage_RawProviderException_IsNotAttachedUnredacted()
    {
        var raw = new InvalidOperationException("rejected alice@example.com, OTP 482913");
        var client = new FailingEmailClient(new MessageResult { Succeeded = false, Exception = raw }, new RecordingMessageService<EmailMessage>());

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.NotSame(raw, ex.InnerException);
        Assert.DoesNotContain("alice", ex.ToString());
        Assert.DoesNotContain("482913", ex.ToString());
        Assert.DoesNotContain("alice", JsonConvert.SerializeObject(ex));
    }

    [Fact]
    public void ToString_NeverWalksIntoARawInnerException()
    {
        var ex = new MessageException("send failed", new InvalidOperationException("secret alice@example.com 482913"), "X");

        Assert.DoesNotContain("alice", ex.ToString());
        Assert.DoesNotContain("482913", ex.ToString());
        Assert.Contains("InvalidOperationException", ex.ToString());
        Assert.Contains("InvalidOperationException", ex.InnerException!.Message);
    }

    [Fact]
    public void Sanitize_KeepsMessageExceptions_RedactsOthers_AndNullStaysNull()
    {
        var already = new MessageException("x", "C");

        Assert.Same(already, MessageException.Sanitize(already));
        Assert.Null(MessageException.Sanitize(null));
        var clean = MessageException.Sanitize(new Exception("to bob@example.org", new Exception("inner 482913")));
        Assert.DoesNotContain("bob", clean!.Message);
        Assert.Null(clean.InnerException);
    }

    [Fact]
    public async Task SendMessage_ProviderFailsWithoutException_StillThrowsMessageException()
    {
        var client = new FailingEmailClient(new MessageResult { Succeeded = false }, new RecordingMessageService<EmailMessage>());

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Equal("Failed to send message", ex.Detail);
    }

    [Fact]
    public void RawInner_SerialisedWholeByNewtonsoftAndStj_DoesNotLeak()
    {
        // Core's legacy middleware serialises the whole exception object (a Core issue, reported). The constructor itself
        // now replaces a raw inner exception with a redacted copy, so safety no longer depends on every caller.
        var raw = new InvalidOperationException("rejected alice@example.com, OTP 482913");
        var ex = new MessageException("send failed", raw, "NOTIFICATION_FAILED");

        var newtonsoft = JsonConvert.SerializeObject(new { message = ex.Message, code = ex.ErrorCode, exception = ex });
        var stj = System.Text.Json.JsonSerializer.Serialize(ex);

        Assert.NotSame(raw, ex.InnerException);
        foreach (var body in new[] { newtonsoft, stj, ex.ToString() })
        {
            Assert.DoesNotContain("alice", body);
            Assert.DoesNotContain("482913", body);
        }
    }

    [Fact]
    public void RawInner_StackFramesAreKeptForServerLogs()
    {
        Exception raw;
        try { ThrowSomething(); raw = null!; } catch (InvalidOperationException e) { raw = e; }

        var ex = new MessageException("send failed", raw, "X");

        Assert.Contains(nameof(ThrowSomething), ex.ToString());
        Assert.Contains(nameof(ThrowSomething), ex.InnerException!.StackTrace!);
    }

    private static void ThrowSomething() => throw new InvalidOperationException("boom alice@example.com");

    [Fact]
    public void Detail_SixDigitOtp_IsRedacted()
    {
        var ex = new MessageException("Your OTP is 482913, sent to bob@example.org", "X");

        Assert.DoesNotContain("482913", ex.Detail);
        Assert.DoesNotContain("482913", ex.ToString());
    }
}
