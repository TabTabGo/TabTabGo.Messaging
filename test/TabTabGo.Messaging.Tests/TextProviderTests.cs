using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Text.SmartSmsGateway;
using TabTabGo.Messaging.Text.Twilio;
using TabTabGo.Messaging.TestKit;
using Twilio.Clients;
using Twilio.Http;

namespace TabTabGo.Messaging.Tests;

/// <summary>Happy and failure paths of the v8 SmartSmsGateway and Twilio clients, with recorded HTTP and a fake REST client.</summary>
public class TextProviderTests : OfflineTest
{
    // ---- SmartSmsGateway -----------------------------------------------------------------------------------------

    private static SmartSmsGatewayMessagingClient Smart(RecordedHttpMessageHandler handler) => new(
        Options.Create(new SmartSmsGatewayConfiguration { Username = "user", Password = "not-a-real-value", RequestUrl = "https://sms.example.test/send", SenderId = "SENDER" }),
        NullLogger<SmartSmsGatewayMessagingClient>.Instance, null!, () => new System.Net.Http.HttpClient(handler, disposeHandler: false));

    [Fact]
    public async Task SmartSms_SendText_Succeeds_AndPostsTheDocumentedShape()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK,
            "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"m1\",\"status\":\"OK\"}]}}");

        var result = await Smart(handler).SendText(new[] { "+15550100", "+15550101" }, "hello");

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { "m1" }, (string[])result.IdentifierToken);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://sms.example.test/send", request.Uri!.ToString());
        var message = JObject.Parse(request.Body!)["data"]!["messages"]![0]!;
        Assert.Equal("hello", (string)message["text"]!);
        Assert.Equal("SENDER", (string)message["sender"]!);
        Assert.Equal(2, ((JArray)message["receiver"]!).Count);
    }

    [Fact]
    public async Task SmartSms_SendText_JsonContentType_PassesTheDocumentThrough()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, "{\"data\":{\"status\":\"SUCCESS\",\"responses\":[]}}");

        var result = await Smart(handler).SendText(new[] { "+15550100" }, "{\"text\":\"raw\",\"unicode\":1}", ContentType.Json);

        Assert.True(result.Succeeded);
        Assert.Equal("raw", (string)JObject.Parse(handler.Requests[0].Body!)["data"]!["messages"]![0]!["text"]!);
    }

    [Fact]
    public async Task SmartSms_SendText_UnsupportedContentType_ThrowsMessageException()
    {
        var ex = await Assert.ThrowsAsync<MessageException>(() => Smart(new RecordedHttpMessageHandler()).SendText(new[] { "+1" }, "x", ContentType.Html));

        Assert.Equal("MESSAGING_TEXT_SSG_NOT_SUPPORTED_TYPE", ex.Code);
    }

    [Fact]
    public async Task SmartSms_SendText_HttpFailure_Throws()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.InternalServerError, "oops");

        await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => Smart(handler).SendText(new[] { "+15550100" }, "hello"));
    }

    [Fact]
    public async Task SmartSms_SendText_ProviderErrorBody_ThrowsGenericMessageWithRedactedDetail()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK,
            "{\"data\":{\"status\":\"ERROR\",\"error\":\"number +971501234567 rejected\"}}");

        var ex = await Assert.ThrowsAsync<MessageException>(() => Smart(handler).SendText(new[] { "+971501234567" }, "hello"));

        Assert.Equal("MESSAGING_TEXT_SSG_SEND_ERROR", ex.Code);
        Assert.DoesNotContain("971501234567", ex.Message);
        Assert.DoesNotContain("971501234567", ex.Detail);
    }

    [Fact]
    public async Task SmartSms_SendText_PerMessageError_ThrowsMessageException()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK,
            "{\"data\":{\"status\":\"PARTIAL\",\"responses\":[{\"messageid\":\"m1\",\"status\":\"FAILED\",\"error\":\"bad sender\"}]}}");

        var ex = await Assert.ThrowsAsync<MessageException>(() => Smart(handler).SendText(new[] { "+15550100" }, "hello"));

        Assert.Equal("bad sender", ex.Detail);
    }

    [Fact]
    public async Task SmartSms_SendText_EmptyBody_ThrowsMessageException()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, "");

        await Assert.ThrowsAsync<MessageException>(() => Smart(handler).SendText(new[] { "+15550100" }, "hello"));
    }

    // ---- Twilio ---------------------------------------------------------------------------------------------------

    private static Mock<ITwilioRestClient> TwilioClient(string status, List<Request> seen, string? errorCode = null)
    {
        var client = new Mock<ITwilioRestClient>();
        client.SetupGet(c => c.AccountSid).Returns("ACtestaccount");
        var counter = 0;
        client.Setup(c => c.RequestAsync(It.IsAny<Request>())).ReturnsAsync((Request r) =>
        {
            seen.Add(r);
            var json = $"{{\"sid\":\"SM{++counter}\",\"status\":\"{status}\",\"to\":\"+15550100\",\"body\":\"hi\",\"error_code\":{errorCode ?? "null"},\"error_message\":null}}";
            return new Response(HttpStatusCode.Created, json);
        });
        return client;
    }

    private static TwilioConfiguration TwilioConfig(string? serviceSid = null) =>
        new() { AccountsId = "ACtestaccount", AuthToken = "test-value", SenderId = "+10000000000", MessagingServiceSid = serviceSid! };

    [Fact]
    public async Task TwilioSms_SendText_OneRequestPerRecipient_ReturnsSids()
    {
        var seen = new List<Request>();
        var client = new TwilioSmsMessagingClient(Options.Create(TwilioConfig()), NullLogger<TwilioSmsMessagingClient>.Instance, null!, TwilioClient("queued", seen).Object);

        var result = await client.SendText(new[] { "+15550100", "+15550101" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { "SM1", "SM2" }, (string[])result.IdentifierToken);
        Assert.Equal(2, seen.Count);
        Assert.Contains(seen[0].PostParams, p => p.Key == "From" && p.Value == "+10000000000");
        Assert.Contains(seen[0].PostParams, p => p.Key == "Body" && p.Value == "hi");
        Assert.Contains("ACtestaccount", seen[0].Uri.ToString());
    }

    [Fact]
    public async Task TwilioSms_SendText_WithMessagingServiceSid_UsesItInsteadOfFrom()
    {
        var seen = new List<Request>();
        var client = new TwilioSmsMessagingClient(Options.Create(TwilioConfig("MGservice")), NullLogger<TwilioSmsMessagingClient>.Instance, null!, TwilioClient("queued", seen).Object);

        await client.SendText(new[] { "+15550100" }, "hi");

        Assert.Contains(seen[0].PostParams, p => p.Key == "MessagingServiceSid" && p.Value == "MGservice");
        Assert.DoesNotContain(seen[0].PostParams, p => p.Key == "From");
    }

    [Fact]
    public async Task TwilioSms_SendText_FailedStatus_ThrowsMessageException_WithoutNumberInMessage()
    {
        var seen = new List<Request>();
        var client = new TwilioSmsMessagingClient(Options.Create(TwilioConfig()), NullLogger<TwilioSmsMessagingClient>.Instance, null!, TwilioClient("failed", seen, "30003").Object);

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { "+15550100" }, "hi"));

        Assert.DoesNotContain("15550100", ex.Message);
        Assert.DoesNotContain("15550100", ex.Detail);
    }

    [Fact]
    public async Task TwilioWhatsApp_SendText_PrefixesNumbersWithWhatsapp()
    {
        var seen = new List<Request>();
        var client = new TwilioWhatsAppMessagingClient(Options.Create(TwilioConfig()), NullLogger<TwilioSmsMessagingClient>.Instance, null!, TwilioClient("queued", seen).Object);

        var result = await client.SendText(new[] { "+15550100" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Contains(seen[0].PostParams, p => p.Key == "To" && p.Value == "whatsapp:+15550100");
        Assert.Contains(seen[0].PostParams, p => p.Key == "From" && p.Value == "whatsapp:+10000000000");
    }

    [Fact]
    public async Task TwilioWhatsApp_SendText_FailedStatus_Throws()
    {
        var seen = new List<Request>();
        var client = new TwilioWhatsAppMessagingClient(Options.Create(TwilioConfig()), NullLogger<TwilioSmsMessagingClient>.Instance, null!, TwilioClient("failed", seen, "63016").Object);

        await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { "+15550100" }, "hi"));
    }
}
