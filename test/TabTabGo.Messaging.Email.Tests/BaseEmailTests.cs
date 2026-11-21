using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.Tests;

/// <summary>The v10 send contract of <see cref="BaseEmailMessagingClient"/> (ADR 0005, MSG-11..MSG-18, B10-3, B10-5).</summary>
public class BaseEmailTests : OfflineTest
{
    private sealed class TestEmailClient : BaseEmailMessagingClient
    {
        public MessageResult Result { get; set; } = new() { Succeeded = true, IdentifierToken = "tok" };
        public Exception? Throw { get; set; }
        public MailAddress? From { get; private set; }
        public List<MailAddress> To { get; private set; } = new();
        public List<MailAddress> Cc { get; private set; } = new();
        public List<(string Name, byte[] Bytes)> Attachments { get; } = new();
        public CancellationToken Token { get; private set; }
        public MessagePriority Priority { get; private set; }
        public int Calls { get; private set; }

        public TestEmailClient(IMessageService<EmailMessage>? service = null, EmailConfiguration? config = null)
            : base(NullLogger<BaseEmailMessagingClient>.Instance,
                Options.Create(config ?? new EmailConfiguration { FromEmail = "default@example.test", FromEmailDisplay = "Default" }), service)
        {
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
            IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
            MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default)
        {
            Calls++;
            From = from;
            To = to.ToList();
            Cc = cc?.ToList() ?? new List<MailAddress>();
            Token = cancellationToken;
            Priority = messagePriority;
            foreach (var file in files ?? new List<KeyValuePair<string, Stream>>())
            {
                using var ms = new MemoryStream();
                file.Value.CopyTo(ms);
                Attachments.Add((file.Key, ms.ToArray()));
            }

            if (Throw != null) throw Throw;
            return Task.FromResult(Result);
        }
    }

    private static EmailMessage Email(bool withSender = true)
    {
        var message = new EmailMessage { Subject = "s", Body = "b" };
        if (withSender) message.AddSender(new Sender { Email = "from@example.test", DisplayName = "From" });
        message.AddRecipient(new Recipient { Email = "to@example.test" });
        return message;
    }

    [Fact]
    public async Task SendMessage_ProviderFails_NoMessageService_Throws()
    {
        var client = new TestEmailClient { Result = new MessageResult { Succeeded = false } };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Equal("MESSAGING_EMAIL_SEND_FAILED", ex.Code);
        Assert.Equal(502, (int)ex.HttpStatusCode);
    }

    [Fact]
    public async Task SendMessage_NoSender_UsesConfiguredFrom()
    {
        var client = new TestEmailClient();

        Assert.True(await client.SendMessage(Email(withSender: false)));

        Assert.Equal("default@example.test", client.From!.Address);
        Assert.Equal("Default", client.From.DisplayName);
    }

    [Fact]
    public async Task SendMessage_NoSenderAndNoConfiguredFrom_ArgumentException()
    {
        var client = new TestEmailClient(config: new EmailConfiguration());

        await Assert.ThrowsAsync<ArgumentException>(() => client.SendMessage(Email(withSender: false)));
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task SendMessage_NoRecipients_Throws400_AndRecordsNothing()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new TestEmailClient(service);
        var message = new EmailMessage { Subject = "s", Body = "b" };
        message.AddSender(new Sender { Email = "from@example.test" });

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(message));

        Assert.Equal("MESSAGING_NO_RECIPIENTS", ex.Code);
        Assert.Equal(400, (int)ex.HttpStatusCode);
        Assert.Empty(service.Events);
    }

    [Fact]
    public async Task SendMessage_WithFiles_PassesAttachments()
    {
        var client = new TestEmailClient();
        var message = Email();
        message.Files!.Add(new MessageFile { FileName = "a.txt", Content = new byte[] { 1, 2, 3 } });

        await client.SendMessage(message);

        var attachment = Assert.Single(client.Attachments);
        Assert.Equal("a.txt", attachment.Name);
        Assert.Equal(new byte[] { 1, 2, 3 }, attachment.Bytes);
    }

    [Fact]
    public async Task SendMessage_Cancelled_PropagatesToken()
    {
        var client = new TestEmailClient();
        using var cts = new CancellationTokenSource();

        await client.SendMessage(Email(), cts.Token);

        Assert.Equal(cts.Token, client.Token);
    }

    [Fact]
    public async Task SendMessage_PriorityIsPassed()
    {
        var client = new TestEmailClient();
        var message = Email();
        message.Priority = MessagePriority.High;

        await client.SendMessage(message);

        Assert.Equal(MessagePriority.High, client.Priority);
    }

    [Fact]
    public async Task SendMessage_IdentifierToken_Stored()
    {
        var client = new TestEmailClient();
        var message = Email();

        await client.SendMessage(message);

        Assert.Equal("tok", message.ExtraProperties["IdentifierToken"]);
    }

    [Fact]
    public async Task SendMessage_Fails_FailRecordedOnce()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new TestEmailClient(service) { Result = new MessageResult { Succeeded = false } };

        await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
    }

    [Fact]
    public async Task SendMessage_ProviderThrows_FailRecordedOnce_AndWrappedRedacted()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new TestEmailClient(service) { Throw = new InvalidOperationException("down") };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Email()));

        Assert.Equal(MessagingErrorCodes.EmailSendFailed, ex.ErrorCode);
        Assert.Contains("InvalidOperationException", ex.InnerException!.ToString());

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Fail }, service.Events);
    }

    [Fact]
    public async Task Broadcast_Sends()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new TestEmailClient(service);

        Assert.True(await client.Broadcast(Email()));

        Assert.Equal(1, client.Calls);
        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, service.Events);
    }

    [Fact]
    public async Task Broadcast_SaveFalse_SendsAndRecordsNothing()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new TestEmailClient(service);

        Assert.True(await client.Broadcast(Email(), saveMessage: false));

        Assert.Equal(1, client.Calls);
        Assert.Empty(service.Events);
    }

    [Fact]
    public async Task Broadcast_AllFail_Throws()
    {
        var client = new TestEmailClient { Result = new MessageResult { Succeeded = false } };

        await Assert.ThrowsAsync<MessageException>(() => client.Broadcast(Email(), saveMessage: false));
    }

    [Fact]
    public async Task UpdateMessage_NotSupported()
    {
        var client = new TestEmailClient();

        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => client.UpdateMessage(Guid.NewGuid(), new EmailMessage()));

        Assert.Contains("cannot be edited", ex.Message);
    }

    [Fact]
    public async Task SendEmail_StringOverload_NullCcBcc_Sends()
    {
        var client = new TestEmailClient();

        var result = await client.SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "s", "b", false, null);

        Assert.True(result.Succeeded);
        Assert.Empty(client.Cc);
    }

    [Fact]
    public void EmailConfiguration_HasTheV10Defaults()
    {
        var config = new EmailConfiguration();

        Assert.Equal(EmailSecurity.Auto, config.Security);
        Assert.Equal(TimeSpan.FromSeconds(30), config.Timeout);
        Assert.False(config.AllowInvalidCertificates);
        Assert.True(config.EnableSSL);
    }

    [Fact]
    public void EmailSecurity_ValuesArePinned() =>
        Assert.Equal(new[] { "Auto", "None", "StartTls", "SslOnConnect" }, Enum.GetNames<EmailSecurity>());
}
