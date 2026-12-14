using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text.SmartSmsGateway;

namespace TabTabGo.Messaging.Text.SmartSmsGateway.Tests;

/// <summary>SmartSmsGateway fixes MSG-50..MSG-52 and the unwrapped HTTP failure.</summary>
public class SmartSmsV10Tests : OfflineTest
{
    private static readonly IOptions<SmartSmsGatewayConfiguration> Config = Options.Create(new SmartSmsGatewayConfiguration
    {
        Username = "user", Password = "pw", RequestUrl = "https://sms.example.test/send", SenderId = "CONFIGURED",
    });

    private static (SmartSmsGatewayMessagingClient Client, RecordedHttpMessageHandler Handler, Mock<IHttpClientFactory> Factory) Rig(params (HttpStatusCode Status, string Body)[] responses)
    {
        var handler = new RecordedHttpMessageHandler();
        foreach (var (status, body) in responses) handler.Respond(status, body);
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, disposeHandler: false));
        return (new SmartSmsGatewayMessagingClient(Config, NullLogger<SmartSmsGatewayMessagingClient>.Instance, null, factory.Object), handler, factory);
    }

    private const string Ok = "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"m1\",\"status\":\"OK\"}]}}";

    [Fact]
    public async Task Send_UsesNamedHttpClient()
    {
        var (client, _, factory) = Rig((HttpStatusCode.OK, Ok));

        await client.SendText(new[] { "+15550100" }, "hi");

        factory.Verify(f => f.CreateClient("TabTabGo.Messaging.SmartSmsGateway"), Times.Once);
    }

    [Fact]
    public async Task SendText_From_UsedAsSender()
    {
        var (client, handler, _) = Rig((HttpStatusCode.OK, Ok), (HttpStatusCode.OK, Ok));

        await client.SendText(new[] { "+15550100" }, "hi", from: "ALPHA");
        await client.SendText(new[] { "+15550100" }, "hi");

        Assert.Equal("ALPHA", (string)JObject.Parse(handler.Requests[0].Body!)["data"]!["messages"]![0]!["sender"]!);
        Assert.Equal("CONFIGURED", (string)JObject.Parse(handler.Requests[1].Body!)["data"]!["messages"]![0]!["sender"]!);
    }

    [Fact]
    public async Task SendText_ThreeRecipients_AllIdsReturned()
    {
        const string body = "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"a\",\"status\":\"OK\"},{\"messageid\":\"b\",\"status\":\"OK\"},{\"messageid\":\"c\",\"status\":\"OK\"}]}}";
        var (client, _, _) = Rig((HttpStatusCode.OK, body));

        var result = await client.SendText(new[] { "+1", "+2", "+3" }, "hi");

        Assert.Equal(new[] { "a", "b", "c" }, (string[])result.IdentifierToken!);
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task SendText_ErrorOnALaterRecipient_IsReported()
    {
        const string body = "{\"data\":{\"status\":\"ERROR\",\"responses\":[{\"messageid\":\"a\",\"status\":\"OK\"},{\"messageid\":\"b\",\"status\":\"FAILED\",\"error\":\"rejected\"}]}}";
        var (client, _, _) = Rig((HttpStatusCode.OK, body));

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { "+1", "+2" }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SSG_SEND_ERROR", ex.Code);
        Assert.Contains("rejected", ex.Detail);
    }

    [Fact]
    public async Task SendText_HttpFailure_IsAMessageException_NotAnHttpRequestException()
    {
        var (client, _, _) = Rig((HttpStatusCode.InternalServerError, "<html>down</html>"));

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { "+15550100" }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SEND_FAILED", ex.Code);
    }

    [Fact]
    public async Task SendText_TransportFailure_IsAMessageException()
    {
        var handler = new RecordedHttpMessageHandler().Throw(new HttpRequestException("refused for +15550100"));
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient(handler, disposeHandler: false));
        var client = new SmartSmsGatewayMessagingClient(Config, NullLogger<SmartSmsGatewayMessagingClient>.Instance, null, factory.Object);

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { "+15550100" }, "hi"));

        Assert.DoesNotContain("15550100", ex.ToString());
    }

    [Fact]
    public async Task SendText_Cancelled_Cancels()
    {
        var (client, _, _) = Rig((HttpStatusCode.OK, Ok));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendText(new[] { "+15550100" }, "hi", cancellationToken: cts.Token));
    }

    [Fact]
    public void Constructor_TwoAndThreeArgumentCalls_Compile()
    {
        var two = new SmartSmsGatewayMessagingClient(Config, NullLogger<SmartSmsGatewayMessagingClient>.Instance);
        var three = new SmartSmsGatewayMessagingClient(Config, NullLogger<SmartSmsGatewayMessagingClient>.Instance, new RecordingMessageService<TextMessage>());

        Assert.NotNull(two);
        Assert.NotNull(three);
    }

    [Theory]
    [InlineData("[[{\"status\":\"OK\"}]]")]
    [InlineData("[\"x\"]")]
    [InlineData("[1]")]
    public async Task SendText_AnAnswerThatIsNotAnObject_IsAMessageException(string responses)
    {
        var body = "{\"data\":{\"status\":\"OK\",\"responses\":" + responses + "}}";
        var (client, _, _) = Rig((HttpStatusCode.OK, body));

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { "+1" }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SSG_SEND_ERROR", ex.Code);
    }

    [Fact]
    public async Task SendText_ANullEntryAfterADeliveredOne_IsAPartialSuccess_NotAThrow()
    {
        const string body = "{\"data\":{\"status\":\"OK\",\"responses\":[{\"status\":\"OK\",\"messageid\":\"1\"},null]}}";
        var (client, _, _) = Rig((HttpStatusCode.OK, body));

        var result = await client.SendText(new[] { "+1", "+2" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(1, Convert.ToInt32(result.Properties!["failed"]));
        Assert.Equal(new[] { "1" }, (string[])result.IdentifierToken!);
    }

    [Theory]
    [InlineData("{\"status\":\"OK\"}")]
    [InlineData("\"x\"")]
    [InlineData("1")]
    public async Task SendText_ResponsesThatIsNotAnArray_IsAMessageException(string responses)
    {
        var body = "{\"data\":{\"status\":\"OK\",\"responses\":" + responses + "}}";
        var (client, _, _) = Rig((HttpStatusCode.OK, body));

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { "+1" }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SSG_SEND_ERROR", ex.Code);
    }

    [Fact]
    public async Task SendText_NullResponses_StaysNoAnswers()
    {
        var (client, _, _) = Rig((HttpStatusCode.OK, "{\"data\":{\"status\":\"OK\",\"responses\":null}}"));

        var result = await client.SendText(new[] { "+1" }, "hi");

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task SendText_TopLevelOkButEveryRecipientFailed_IsAnError_NotSent()
    {
        const string body = "{\"data\":{\"status\":\"OK\",\"responses\":[{\"status\":\"ERROR\",\"error\":\"invalid number\"}]}}";
        var (client, _, _) = Rig((HttpStatusCode.OK, body));

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { "+1" }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SSG_SEND_ERROR", ex.Code);
        Assert.Contains("invalid number", ex.Detail);
    }

    [Fact]
    public async Task SendText_TopLevelOkAndSomeRecipientsFailed_IsASuccess_WithTheFailedCount()
    {
        const string body = "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"a\",\"status\":\"OK\"},{\"status\":\"ERROR\",\"error\":\"invalid number\"}]}}";
        var (client, _, _) = Rig((HttpStatusCode.OK, body));

        var result = await client.SendText(new[] { "+1", "+2" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { "a" }, (string[])result.IdentifierToken!);
        Assert.Equal(1, Convert.ToInt32(result.Properties!["failed"]));
    }

    [Fact]
    public async Task SendText_AllRecipientsOk_IsASuccess_WithNoFailures()
    {
        var (client, _, _) = Rig((HttpStatusCode.OK, Ok));

        var result = await client.SendText(new[] { "+1" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(0, Convert.ToInt32(result.Properties!["failed"]));
    }

    [Fact]
    public async Task SendText_TopLevelOkWithNoAnswers_StaysASuccess()
    {
        var (client, _, _) = Rig((HttpStatusCode.OK, "{\"data\":{\"status\":\"OK\"}}"));

        var result = await client.SendText(new[] { "+1" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Empty((string[])result.IdentifierToken!);
    }
}
