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
            List<KeyValuePair<string, Stream>> files, Enums.MessagePriority messagePriority = Enums.MessagePriority.Normal,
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
    public void KnownCoreIssue_LegacyMiddlewareShape_RendersInnerException()
    {
        // KNOWN CORE ISSUE (reported to the owner, Core is not changed here): Core 8's ErrorHandlingMiddleware serialises the
        // whole exception object, so an INNER exception is rendered to API clients. This test pins the current leak so
        // it is noticed when Core is fixed; MessageException itself (Message, Detail) stays clean.
        var inner = new InvalidOperationException("rejected alice@example.com, OTP 482913");
        var ex = new MessageException("send failed", inner, "NOTIFICATION_FAILED");

        var body = JsonConvert.SerializeObject(new { message = ex.Message, code = ex.ErrorCode, exception = ex });

        Assert.Contains("alice@example.com", body);
        Assert.DoesNotContain("Detail", body);
        Assert.DoesNotContain("alice", ex.Message);
        Assert.DoesNotContain("alice", ex.Detail);
    }

    [Fact]
    public void Detail_SixDigitOtp_IsRedacted()
    {
        var ex = new MessageException("Your OTP is 482913, sent to bob@example.org", "X");

        Assert.DoesNotContain("482913", ex.Detail);
        Assert.DoesNotContain("482913", ex.ToString());
    }
}
