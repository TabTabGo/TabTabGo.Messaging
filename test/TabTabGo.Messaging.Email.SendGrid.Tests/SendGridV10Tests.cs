using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.SendGrid;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.SendGrid.Tests;

/// <summary>SendGrid fixes MSG-28..MSG-30 and the failure result shape (ADR 0005).</summary>
public class SendGridV10Tests : OfflineTest
{
    private static (SendGridEmailMessagingClient Client, RecordedHttpMessageHandler Handler) Client(params string[] fixtures)
    {
        var handler = new RecordedHttpMessageHandler();
        foreach (var fixture in fixtures) handler.RespondFromFixture("sendgrid", fixture);
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        var config = Options.Create(new SendGridConfiguration { ApiKey = "test-key", FromEmail = "from@example.test", FromEmailDisplay = "From" });
        return (new SendGridEmailMessagingClient(NullLogger<SendGridEmailMessagingClient>.Instance, config, null, factory.Object), handler);
    }

    private static readonly MailAddress From = new("from@example.test");
    private static readonly MailAddress[] To = { new("to@example.test") };

    // SendGrid v3 carries per-message headers inside the personalization.
    private static JToken Headers(RecordedHttpMessageHandler handler) => JObject.Parse(handler.Requests[0].Body!)["personalizations"]![0]!["headers"]!;

    [Fact]
    public async Task Send_AttachmentAtEnd_Rewound()
    {
        var (client, handler) = Client("accepted-202");
        var stream = new MemoryStream("abc"u8.ToArray()) { Position = 3 };

        await client.SendEmail(From, To, null, null, "s", "b", false, new List<KeyValuePair<string, Stream>> { new("a.txt", stream) });

        var body = JObject.Parse(handler.Requests[0].Body!);
        Assert.Equal(Convert.ToBase64String("abc"u8.ToArray()), (string)body["attachments"]![0]!["content"]!);
    }

    [Fact]
    public async Task Send_TwoAttachments_BothSent()
    {
        var (client, handler) = Client("accepted-202");
        var files = new List<KeyValuePair<string, Stream>> { new("a.txt", new MemoryStream("a"u8.ToArray())), new("b.txt", new MemoryStream("b"u8.ToArray())) };

        await client.SendEmail(From, To, null, null, "s", "b", false, files);

        Assert.Equal(2, JObject.Parse(handler.Requests[0].Body!)["attachments"]!.Count());
    }

    [Fact]
    public async Task Send_NullTo_ArgumentException()
    {
        var (client, _) = Client("accepted-202");

        await Assert.ThrowsAsync<ArgumentNullException>(() => client.SendEmail(From, null!, null, null, "s", "b", false, null));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SendEmail(From, Array.Empty<MailAddress>(), null, null, "s", "b", false, null));
    }

    [Fact]
    public async Task Send_TokenPassed()
    {
        var (client, _) = Client("accepted-202");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendEmail(From, To, null, null, "s", "b", false, null, MessagePriority.Normal, cts.Token));
    }

    [Fact]
    public async Task Send_FiveArgumentOverload_PassesTheToken()
    {
        var (client, _) = Client("accepted-202");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendEmail(From, To, "s", "b", false, cts.Token));
    }

    [Fact]
    public async Task Send_HighPriority_SetsHeaders()
    {
        var (client, handler) = Client("accepted-202");

        await client.SendEmail(From, To, null, null, "s", "b", false, null, MessagePriority.High);

        var headers = Headers(handler);
        Assert.Equal("1", (string)headers["X-Priority"]!);
        Assert.Equal("high", (string)headers["Importance"]!);
    }

    [Fact]
    public async Task Send_LowPriority_SetsHeaders()
    {
        var (client, handler) = Client("accepted-202");

        await client.SendEmail(From, To, null, null, "s", "b", false, null, MessagePriority.Low);

        var headers = Headers(handler);
        Assert.Equal("5", (string)headers["X-Priority"]!);
        Assert.Equal("low", (string)headers["Importance"]!);
    }

    [Fact]
    public async Task Send_NormalPriority_SetsNoPriorityHeaders()
    {
        var (client, handler) = Client("accepted-202");

        await client.SendEmail(From, To, null, null, "s", "b", false, null);

        Assert.Null(JObject.Parse(handler.Requests[0].Body!)["personalizations"]![0]!["headers"]);
    }

    [Fact]
    public async Task Send_Unauthorized_ResultHasCodeAndSafeMessage_AndASanitisedException()
    {
        var (client, _) = Client("unauthorized-401");

        var result = await client.SendEmail(From, To, null, null, "s", "b", false, null);

        Assert.False(result.Succeeded);
        Assert.Equal("MESSAGING_EMAIL_SEND_FAILED", result.ErrorCode);
        Assert.Equal("The email could not be sent.", result.ErrorMessage);
        Assert.IsType<MessageException>(result.Exception);
        Assert.DoesNotContain("test-key", result.Exception!.ToString());
    }

    [Fact]
    public async Task Send_TransportFailure_IsAFailedResult()
    {
        var handler = new RecordedHttpMessageHandler().Throw(new HttpRequestException("connection refused"));
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient(handler, disposeHandler: false));
        var client = new SendGridEmailMessagingClient(NullLogger<SendGridEmailMessagingClient>.Instance,
            Options.Create(new SendGridConfiguration { ApiKey = "k" }), null, factory.Object);

        var result = await client.SendEmail(From, To, null, null, "s", "b", false, null);

        Assert.False(result.Succeeded);
        Assert.Equal("MESSAGING_EMAIL_SEND_FAILED", result.ErrorCode);
    }
}
