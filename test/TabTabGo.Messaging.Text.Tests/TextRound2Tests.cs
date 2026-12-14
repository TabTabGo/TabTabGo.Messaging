using Microsoft.Extensions.Logging.Abstractions;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text;

namespace TabTabGo.Messaging.Text.Tests;

/// <summary>Round-2 fixes of <see cref="BaseTextMessagingClient"/>: no duplicate row on a re-send, the failure status and its token.</summary>
public class TextRound2Tests : OfflineTest
{
    private sealed class Client : BaseTextMessagingClient
    {
        public Func<CancellationToken, MessageResult>? Behaviour { get; set; }

        public Client(IMessageService<TextMessage>? service)
            : base(NullLogger<BaseTextMessagingClient>.Instance, service)
        {
        }

        public override Task<MessageResult> SendText(IEnumerable<string> recipients, string body, ContentType contentType = ContentType.Text,
            List<KeyValuePair<string, Stream>>? files = null, string? from = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Behaviour?.Invoke(cancellationToken) ?? new MessageResult { Succeeded = true });
    }

    private static TextMessage Text()
    {
        var message = new TextMessage { Body = "hello" };
        message.AddRecipient(new Recipient { PhoneNumber = "+971501234567" });
        return message;
    }

    [Fact]
    public async Task SendMessage_NewMessage_IsCreatedOnce()
    {
        var service = new RecordingMessageService<TextMessage> { Stored = false };

        await new Client(service).SendMessage(Text());

        Assert.Equal(1, service.Creates);
    }

    [Fact]
    public async Task SendMessage_ResendOfAStoredMessage_DoesNotCreateAgain()
    {
        var service = new RecordingMessageService<TextMessage> { Stored = true };
        var client = new Client(service);
        var message = Text();

        await client.SendMessage(message);
        await client.SendMessage(message);

        Assert.Equal(0, service.Creates);
        Assert.Equal(new[] { MessageEvent.Sent, MessageEvent.Sent }, service.Events);
    }

    [Fact]
    public async Task SendMessage_MessageWithoutAnId_IsCreated()
    {
        var service = new RecordingMessageService<TextMessage> { Stored = true };
        var message = Text();
        message.Id = Guid.Empty;

        await new Client(service).SendMessage(message);

        Assert.Equal(1, service.Creates);
    }

    [Fact]
    public async Task SendMessage_FailingStatusServiceOnFail_DoesNotMaskTheOriginalException()
    {
        var service = new RecordingMessageService<TextMessage> { ThrowOn = e => e == MessageEvent.Fail };
        var client = new Client(service) { Behaviour = _ => new MessageResult { Succeeded = false, Exception = new InvalidOperationException("down") } };

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Text()));

        Assert.Equal(MessagingErrorCodes.TextSendFailed, ex.ErrorCode);
        Assert.Contains(MessageEvent.Fail, service.Events);
    }

    [Fact]
    public async Task SendMessage_FailIsRecordedWithNone_EvenWhenTheCallersTokenIsCancelledAfterwards()
    {
        var service = new RecordingMessageService<TextMessage>();
        using var cts = new CancellationTokenSource();
        var client = new Client(service) { Behaviour = _ => { cts.Cancel(); throw new InvalidOperationException("down"); } };

        await Assert.ThrowsAsync<MessageException>(() => client.SendMessage(Text(), cts.Token));

        var failIndex = service.Events.IndexOf(MessageEvent.Fail);
        Assert.True(failIndex >= 0);
        Assert.Equal(CancellationToken.None, service.StatusTokens[failIndex]);
    }

    [Fact]
    public async Task SendMessage_Cancelled_RecordsFailWithNone_AndRethrowsTheCancellationUnwrapped()
    {
        var service = new RecordingMessageService<TextMessage>();
        using var cts = new CancellationTokenSource();
        var client = new Client(service) { Behaviour = _ => { cts.Cancel(); throw new OperationCanceledException(cts.Token); } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendMessage(Text(), cts.Token));

        var failIndex = service.Events.IndexOf(MessageEvent.Fail);
        Assert.True(failIndex >= 0);
        Assert.Equal(CancellationToken.None, service.StatusTokens[failIndex]);
    }

    [Fact]
    public async Task SendMessage_CancelledAndTheFailStatusThrows_StillRethrowsTheCancellation()
    {
        var service = new RecordingMessageService<TextMessage> { ThrowOn = e => e == MessageEvent.Fail };
        using var cts = new CancellationTokenSource();
        var client = new Client(service) { Behaviour = _ => { cts.Cancel(); throw new OperationCanceledException(cts.Token); } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendMessage(Text(), cts.Token));
    }
}
