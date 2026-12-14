using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text;

namespace TabTabGo.Messaging.Text.Tests;

/// <summary>The v10 send contract of <see cref="BaseTextMessagingClient"/> (ADR 0005, MSG-43..45, B10-4, B10-5).</summary>
public class BaseTextTests : OfflineTest
{
    private sealed class TestTextClient : BaseTextMessagingClient
    {
        public Func<Task<MessageResult>>? Behaviour { get; set; }
        public List<string> Recipients { get; private set; } = new();
        public string? From { get; private set; }
        public List<(string Name, int Length)> Files { get; } = new();
        public CancellationToken Token { get; private set; }
        public int Calls { get; private set; }

        public TestTextClient(IMessageService<TextMessage>? service = null, ILogger<BaseTextMessagingClient>? logger = null)
            : base(logger ?? NullLogger<BaseTextMessagingClient>.Instance, service)
        {
        }

        public override Task<MessageResult> SendText(IEnumerable<string> recipients, string body, ContentType contentType = ContentType.Text,
            List<KeyValuePair<string, Stream>>? files = null, string? from = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            Recipients = recipients.ToList();
            From = from;
            Token = cancellationToken;
            foreach (var file in files ?? new List<KeyValuePair<string, Stream>>())
            {
                using var ms = new MemoryStream();
                file.Value.CopyTo(ms);
                Files.Add((file.Key, (int)ms.Length));
            }

            return Behaviour?.Invoke() ?? Task.FromResult(new MessageResult { Succeeded = true });
        }
    }

    private static TextMessage Text(bool withRecipient = true)
    {
        var message = new TextMessage { Body = "Your code is 482913" };
        message.AddSender(new Sender { PhoneNumber = "+10000000000" });
        if (withRecipient) message.AddRecipient(new Recipient { PhoneNumber = "+971501234567" });
        return message;
    }

    [Fact]
    public async Task SendMessage_NoMessageService_Sends()
    {
        var client = new TestTextClient();

        Assert.True(await client.SendMessage(Text()));

        Assert.Equal(new[] { "+971501234567" }, client.Recipients);
        Assert.Equal("+10000000000", client.From);
    }

    [Fact]
    public async Task SendMessage_ProviderFails_Throws()
    {
        var service = new RecordingMessageService<TextMessage>();
        var client = new TestTextClient(service) { Behaviour = () => throw new InvalidOperationException("provider down for +971501234567") };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Text()));

        Assert.Equal("MESSAGING_TEXT_SEND_FAILED", ex.Code);
        Assert.Equal(502, (int)ex.HttpStatusCode);
        Assert.DoesNotContain("971501234567", ex.ToString());
        Assert.Equal(new[] { MessageEvent.Fail }, service.Events);
    }

    [Fact]
    public async Task SendMessage_ProviderReturnsFailedResult_Throws()
    {
        var client = new TestTextClient { Behaviour = () => Task.FromResult(new MessageResult { Succeeded = false }) };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Text()));

        Assert.Equal("MESSAGING_TEXT_SEND_FAILED", ex.Code);
    }

    [Fact]
    public async Task SendMessage_ProviderMessageException_KeepsItsProviderCode()
    {
        var client = new TestTextClient { Behaviour = () => throw new MessageException("x", "TWILIO_30003") };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Text()));

        Assert.Equal("TWILIO_30003", ex.Code);
    }

    [Fact]
    public async Task SendMessage_NoRecipients_Throws400_AndRecordsNothing()
    {
        var service = new RecordingMessageService<TextMessage>();
        var client = new TestTextClient(service);

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Text(withRecipient: false)));

        Assert.Equal("MESSAGING_NO_RECIPIENTS", ex.Code);
        Assert.Equal(400, (int)ex.HttpStatusCode);
        Assert.Empty(service.Events);
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task SendMessage_TokenPassed()
    {
        var client = new TestTextClient();
        using var cts = new CancellationTokenSource();

        await client.SendMessage(Text(), cts.Token);

        Assert.Equal(cts.Token, client.Token);
    }

    [Fact]
    public async Task SendMessage_FileWithNullContent_DoesNotThrow()
    {
        var client = new TestTextClient();
        var message = Text();
        message.Files!.Add(new MessageFile { FileName = "empty.txt" });
        message.Files.Add(new MessageFile { FileName = "a.txt", Content = new byte[] { 1, 2 } });

        await client.SendMessage(message);

        Assert.Equal(new[] { ("empty.txt", 0), ("a.txt", 2) }, client.Files);
    }

    [Fact]
    public async Task SendMessage_WithMessageService_RecordsSent()
    {
        var service = new RecordingMessageService<TextMessage>();

        await new TestTextClient(service).SendMessage(Text());

        Assert.Equal(new[] { MessageEvent.Sent }, service.Events);
    }

    [Fact]
    public async Task SendMessage_FailureWithMessageException_LogsItsRedactedText_NotTheNumber()
    {
        var log = new CapturingLogger<BaseTextMessagingClient>();
        var client = new TestTextClient(logger: log)
        {
            Behaviour = () => throw new MessageException("Twilio SMS failed: Sid=SM1 to +971501234567 code 482913", "TWILIO_30003"),
        };

        await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Text()));

        Assert.Contains("TWILIO_30003", log.Text);
        Assert.DoesNotContain("971501234567", log.Text);
        Assert.DoesNotContain("482913", log.Text);
    }

    [Fact]
    public async Task SendMessage_FailureWithAnotherException_LogsOnlyTheTypeName()
    {
        var log = new CapturingLogger<BaseTextMessagingClient>();
        var client = new TestTextClient(logger: log) { Behaviour = () => throw new InvalidOperationException("host-internal-name rejected the code") };

        await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Text()));

        Assert.Contains("InvalidOperationException", log.Text);
        Assert.DoesNotContain("host-internal-name", log.Text);
    }

    [Fact]
    public async Task Broadcast_Sends_AndRecordsWhenSaved()
    {
        var service = new RecordingMessageService<TextMessage>();
        var client = new TestTextClient(service);

        Assert.True(await client.Broadcast(Text()));

        Assert.Equal(1, client.Calls);
        Assert.Equal(new[] { MessageEvent.Sent }, service.Events);
    }

    [Fact]
    public async Task Broadcast_SaveFalse_SendsAndRecordsNothing()
    {
        var service = new RecordingMessageService<TextMessage>();
        var client = new TestTextClient(service);

        Assert.True(await client.Broadcast(Text(), saveMessage: false));

        Assert.Equal(1, client.Calls);
        Assert.Empty(service.Events);
    }

    [Fact]
    public async Task UpdateMessage_NotSupported()
    {
        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => new TestTextClient().UpdateMessage(Guid.NewGuid(), new TextMessage()));

        Assert.Contains("cannot be edited", ex.Message);
    }

    [Fact]
    public void TextConfiguration_AndTextMessage_Defaults()
    {
        Assert.Null(new TextConfiguration().SenderId);
        Assert.Equal(MessageType.Text, new TextMessage().Type);
    }
}
