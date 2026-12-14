using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.Tests;

/// <summary>Round-2 fixes of <see cref="BaseEmailMessagingClient"/>: malformed addresses, the failure status and its token.</summary>
public class EmailRound2Tests : OfflineTest
{
    private sealed class Client : BaseEmailMessagingClient
    {
        public Func<CancellationToken, MessageResult>? Behaviour { get; set; }
        public int Calls { get; private set; }

        public Client(IMessageService<EmailMessage>? service)
            : base(NullLogger<BaseEmailMessagingClient>.Instance, Options.Create(new EmailConfiguration { FromEmail = "default@example.test" }), service)
        {
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
            IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
            MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default)
        {
            Calls++;
            _ = to.ToList(); // the address list is lazy: a malformed address throws here, inside the provider call
            return Task.FromResult(Behaviour?.Invoke(cancellationToken) ?? new MessageResult { Succeeded = true });
        }
    }

    private static EmailMessage Email(string recipient = "to@example.test", string? cc = null, string? sender = "from@example.test")
    {
        var message = new EmailMessage { Subject = "s", Body = "b" };
        if (sender != null) message.AddSender(new Sender { Email = sender });
        message.AddRecipient(new Recipient { Email = recipient });
        if (cc != null) message.Participants!.Add(new Participant { Type = ParticipantType.CarbonCopy, Email = cc });
        return message;
    }

    [Theory]
    [InlineData("not an address <<", null, "from@example.test")]
    [InlineData("to@example.test", "bad cc <<", "from@example.test")]
    [InlineData("to@example.test", null, "bad sender <<")]
    public async Task SendMessage_MalformedAddress_IsAMessageException_AndFailIsRecorded(string recipient, string? cc, string sender)
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new Client(service);

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email(recipient, cc, sender)));

        Assert.Equal(MessagingErrorCodes.EmailSendFailed, ex.ErrorCode);
        Assert.IsAssignableFrom<Exception>(ex.InnerException);
        Assert.DoesNotContain("<<", ex.ToString().Replace("FormatException", string.Empty).Split("Detail:")[0].Split("--->")[0]);
        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
    }

    [Fact]
    public async Task SendMessage_MalformedAddress_WithoutAMessageService_StillWraps()
    {
        var client = new Client(null);

        await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email("not an address <<")));
    }

    [Fact]
    public async Task SendMessage_NoSenderAndNoConfiguredFrom_StaysAnArgumentException()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new NoFromClient(service);

        await Assert.ThrowsAsync<ArgumentException>(() => client.SendMessage(Email(sender: null)));

        Assert.Empty(service.Events);
    }

    private sealed class NoFromClient : BaseEmailMessagingClient
    {
        public NoFromClient(IMessageService<EmailMessage>? service)
            : base(NullLogger<BaseEmailMessagingClient>.Instance, Options.Create(new EmailConfiguration()), service)
        {
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
            IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
            MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default) =>
            Task.FromResult(new MessageResult { Succeeded = true });
    }

    [Fact]
    public async Task SendMessage_FailingStatusServiceOnFail_DoesNotMaskTheOriginalException()
    {
        var service = new RecordingMessageService<EmailMessage> { ThrowOn = e => e == MessageEvent.Fail };
        var client = new Client(service) { Behaviour = _ => new MessageResult { Succeeded = false, Exception = new InvalidOperationException("down") } };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Equal(MessagingErrorCodes.EmailSendFailed, ex.ErrorCode);
        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
    }

    [Fact]
    public async Task SendMessage_CancelledToken_FailIsRecordedWithNoneAndTheCancellationPropagates()
    {
        var service = new RecordingMessageService<EmailMessage>();
        using var cts = new CancellationTokenSource();
        var client = new Client(service) { Behaviour = token => { cts.Cancel(); token.ThrowIfCancellationRequested(); return new MessageResult { Succeeded = true }; } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendMessage(Email(), cts.Token));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
        Assert.Equal(CancellationToken.None, service.StatusTokens[1]);
    }

    private sealed class FromClient : BaseEmailMessagingClient
    {
        public MailAddress? From { get; private set; }

        public FromClient(EmailConfiguration config)
            : base(NullLogger<BaseEmailMessagingClient>.Instance, Options.Create(config), null)
        {
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
            IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
            MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default)
        {
            From = from;
            return Task.FromResult(new MessageResult { Succeeded = true });
        }
    }

    [Fact]
    public async Task SendEmail_StringOverload_WithoutFromEmail_IsTheDocumentedArgumentException()
    {
        var client = new FromClient(new EmailConfiguration());

        await Assert.ThrowsAsync<ArgumentException>(() => client.SendEmail(new[] { "to@example.test" }, null, null, "s", "b", false, null));
    }

    [Fact]
    public async Task SendEmail_StringOverload_KeepsTheConfiguredDisplayName()
    {
        var client = new FromClient(new EmailConfiguration { FromEmail = "default@example.test", FromEmailDisplay = "Default Sender" });

        await client.SendEmail(new[] { "to@example.test" }, null, null, "s", "b", false, null);

        Assert.Equal("default@example.test", client.From!.Address);
        Assert.Equal("Default Sender", client.From.DisplayName);
    }

    [Fact]
    public async Task SendEmail_StringOverload_QuotedConfiguredDisplayName_ArrivesUnescaped()
    {
        var client = new FromClient(new EmailConfiguration { FromEmail = "default@example.test", FromEmailDisplay = "He said \"hi\"" });

        await client.SendEmail(new[] { "to@example.test" }, null, null, "s", "b", false, null);

        Assert.Equal("He said \"hi\"", client.From!.DisplayName);
    }

    [Fact]
    public async Task SendMessage_Cancelled_RecordsFailWithNone_AndRethrowsTheCancellationUnwrapped()
    {
        var service = new RecordingMessageService<EmailMessage>();
        using var cts = new CancellationTokenSource();
        var client = new Client(service) { Behaviour = _ => { cts.Cancel(); throw new OperationCanceledException(cts.Token); } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendMessage(Email(), cts.Token));

        var failIndex = service.Events.IndexOf(MessageEvent.Fail);
        Assert.True(failIndex >= 0);
        Assert.Equal(CancellationToken.None, service.StatusTokens[failIndex]);
    }

    [Fact]
    public async Task SendMessage_CancelledAndTheFailStatusThrows_StillRethrowsTheCancellation()
    {
        var service = new RecordingMessageService<EmailMessage> { ThrowOn = e => e == MessageEvent.Fail };
        using var cts = new CancellationTokenSource();
        var client = new Client(service) { Behaviour = _ => { cts.Cancel(); throw new OperationCanceledException(cts.Token); } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendMessage(Email(), cts.Token));
    }
}
