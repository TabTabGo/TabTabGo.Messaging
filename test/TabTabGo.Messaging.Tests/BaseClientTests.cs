using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Overloads, status sequence and not-implemented members of the v8 base email and text clients.</summary>
public class BaseClientTests : OfflineTest
{
    private sealed class CapturingEmailClient : BaseEmailMessagingClient
    {
        public MailAddress? From { get; private set; }
        public List<MailAddress> To { get; private set; } = new();
        public bool Html { get; private set; }

        public CapturingEmailClient(IMessageService<EmailMessage>? service = null)
            : base(NullLogger<BaseEmailMessagingClient>.Instance,
                Options.Create(new EmailConfiguration { FromEmail = "default@example.test", FromEmailDisplay = "Default" }), service)
        {
        }

        public override Task<MessageResult> SendEmail(MailAddress from, IEnumerable<MailAddress> to, IEnumerable<MailAddress>? cc,
            IEnumerable<MailAddress>? bcc, string subject, string body, bool isBodyHtml, List<KeyValuePair<string, Stream>>? files,
            MessagePriority messagePriority = MessagePriority.Normal, CancellationToken cancellationToken = default)
        {
            From = from;
            To = to.ToList();
            Html = isBodyHtml;
            return Task.FromResult(new MessageResult { Succeeded = true, IdentifierToken = "tok" });
        }
    }

    private sealed class FakeTextClient : BaseTextMessagingClient
    {
        public List<string> Recipients { get; private set; } = new();
        public string? From { get; private set; }
        public bool Fail { get; set; }

        public FakeTextClient(IMessageService<TextMessage>? service = null) : base(NullLogger<BaseTextMessagingClient>.Instance, service)
        {
        }

        public override Task<MessageResult> SendText(IEnumerable<string> recipients, string body, ContentType contentType = ContentType.Text,
            List<KeyValuePair<string, Stream>>? files = null, string? from = null, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new InvalidOperationException("provider down");
            Recipients = recipients.ToList();
            From = from;
            return Task.FromResult(new MessageResult { Succeeded = true });
        }
    }

    [Fact]
    public async Task SendEmail_ToOnlyOverload_UsesConfiguredFrom()
    {
        var client = new CapturingEmailClient();

        await client.SendEmail(new[] { new MailAddress("to@example.test") }, "subject", "body", true);

        Assert.Equal("default@example.test", client.From!.Address);
        Assert.Equal("Default", client.From.DisplayName);
        Assert.True(client.Html);
    }

    [Fact]
    public async Task SendEmail_StringToOverload_UsesConfiguredFrom()
    {
        var client = new CapturingEmailClient();

        await client.SendEmail(new[] { "to@example.test" }, new[] { "cc@example.test" }, new[] { "bcc@example.test" }, "s", "b", false, null!);

        Assert.Equal("default@example.test", client.From!.Address);
        Assert.Equal("to@example.test", client.To.Single().Address);
    }

    [Fact]
    public async Task SendEmail_AddressListOverloadWithCcBcc_UsesConfiguredFrom()
    {
        var client = new CapturingEmailClient();

        await client.SendEmail(new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!);

        Assert.Equal("default@example.test", client.From!.Address);
    }

    [Fact]
    public async Task SendEmail_ExplicitFromOverload_KeepsFrom()
    {
        var client = new CapturingEmailClient();

        await client.SendEmail(new MailAddress("me@example.test"), new[] { new MailAddress("to@example.test") }, "s", "b", false);

        Assert.Equal("me@example.test", client.From!.Address);
    }

    [Fact]
    public async Task SendMessage_Success_RecordsDraftThenSent_AndStoresToken()
    {
        var service = new RecordingMessageService<EmailMessage>();
        var client = new CapturingEmailClient(service);
        var message = new EmailMessage { Subject = "s", Body = "b", ContentType = ContentType.Html, Properties = new Dictionary<string, object>() };
        message.Participants.Add(new Sender { Email = "from@example.test" });
        message.Participants.Add(new Recipient { Email = "to@example.test" });
        message.Participants.Add(new Participant { Type = ParticipantType.CarbonCopy, Email = "cc@example.test" });

        Assert.True(await client.SendMessage(message));

        Assert.Equal(new[] { MessageEvent.Draft, MessageEvent.Sent }, service.Events);
        Assert.Equal("tok", message.Properties["IdentifierToken"]);
        Assert.True(client.Html);
    }

    [Fact]
    public async Task BroadcastAndUpdateMessage_AreNotImplemented_OnV8()
    {
        var client = new CapturingEmailClient();

        await Assert.ThrowsAsync<NotImplementedException>(() => client.Broadcast(new EmailMessage()));
        await Assert.ThrowsAsync<NotImplementedException>(() => client.UpdateMessage(Guid.NewGuid(), new EmailMessage()));
    }

    [Fact]
    public async Task Text_SendMessage_Success_UsesSenderPhoneAsFrom()
    {
        var service = new RecordingMessageService<TextMessage>();
        var client = new FakeTextClient(service);
        var message = new TextMessage { Body = "hi" };
        message.Participants.Add(new Sender { PhoneNumber = "+1000" });
        message.Participants.Add(new Recipient { PhoneNumber = "+15550100" });

        Assert.True(await client.SendMessage(message));

        Assert.Equal("+1000", client.From);
        Assert.Equal(new[] { "+15550100" }, client.Recipients);
        Assert.Equal(new[] { MessageEvent.Sent }, service.Events);
    }

    [Fact]
    public async Task Text_SendMessage_ProviderFails_ReturnsFalse_V8Contract_AndRecordsFail()
    {
        var service = new RecordingMessageService<TextMessage>();
        var client = new FakeTextClient(service) { Fail = true };
        var message = new TextMessage { Body = "hi" };
        message.Participants.Add(new Recipient { PhoneNumber = "+15550100" });

        Assert.False(await client.SendMessage(message));

        Assert.Equal(new[] { MessageEvent.Fail }, service.Events);
    }

    [Fact]
    public async Task Text_BroadcastAndUpdateMessage_AreNotImplemented_OnV8()
    {
        var client = new FakeTextClient();

        await Assert.ThrowsAsync<NotImplementedException>(() => client.Broadcast(new TextMessage()));
        await Assert.ThrowsAsync<NotImplementedException>(() => client.UpdateMessage(Guid.NewGuid(), new TextMessage()));
    }
}
