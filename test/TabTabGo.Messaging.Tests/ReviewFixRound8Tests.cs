using System.Net;
using Azure;
using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Queue.AzureStorage;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text.SmartSmsGateway;

namespace TabTabGo.Messaging.Tests;

/// <summary>Review fixes on the 8.0.0 line: SmartSmsGateway sender and per-recipient failures, sanitised SMTP results, no queue payload in the log.</summary>
public class ReviewFixRound8Tests : OfflineTest
{
    private static SmartSmsGatewayMessagingClient Smart(RecordedHttpMessageHandler handler) => new(
        Options.Create(new SmartSmsGatewayConfiguration { Username = "user", Password = "not-a-real-value", RequestUrl = "https://sms.example.test/send", SenderId = "CONFIGURED" }),
        NullLogger<SmartSmsGatewayMessagingClient>.Instance, null!, () => new System.Net.Http.HttpClient(handler, disposeHandler: false));

    [Fact]
    public async Task SmartSms_FromArgument_IsTheSender_AndTheConfiguredSenderIsTheFallback()
    {
        const string ok = "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"m1\",\"status\":\"OK\"}]}}";
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, ok).Respond(HttpStatusCode.OK, ok);

        await Smart(handler).SendText(new[] { "+15550100" }, "hi", from: "ALPHA");
        await Smart(handler).SendText(new[] { "+15550100" }, "hi");

        Assert.Equal("ALPHA", (string)JObject.Parse(handler.Requests[0].Body!)["data"]!["messages"]![0]!["sender"]!);
        Assert.Equal("CONFIGURED", (string)JObject.Parse(handler.Requests[1].Body!)["data"]!["messages"]![0]!["sender"]!);
    }

    [Fact]
    public async Task SmartSms_TopLevelOkButEveryRecipientFailed_IsAnError()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK,
            "{\"data\":{\"status\":\"OK\",\"responses\":[{\"status\":\"ERROR\",\"error\":\"invalid number\"}]}}");

        var ex = await Assert.ThrowsAsync<MessageException>(() => Smart(handler).SendText(new[] { "+1" }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SSG_SEND_ERROR", ex.Code);
        Assert.Contains("invalid number", ex.Detail);
    }

    [Theory]
    [InlineData("[[{\"status\":\"OK\"}]]")]
    [InlineData("[\"x\"]")]
    [InlineData("[1]")]
    public async Task SmartSms_AnAnswerThatIsNotAnObject_IsAMessageException(string responses)
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, "{\"data\":{\"status\":\"OK\",\"responses\":" + responses + "}}");

        var ex = await Assert.ThrowsAsync<MessageException>(() => Smart(handler).SendText(new[] { "+1" }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SSG_SEND_ERROR", ex.Code);
    }

    [Fact]
    public async Task SmartSms_ANullEntryAfterADeliveredOne_IsAPartialSuccess_NotAThrow()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK,
            "{\"data\":{\"status\":\"OK\",\"responses\":[{\"status\":\"OK\",\"messageid\":\"1\"},null]}}");

        var result = await Smart(handler).SendText(new[] { "+1", "+2" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(1, Convert.ToInt32(result.Properties["failed"]));
        Assert.Equal(new[] { "1" }, (string[])result.IdentifierToken);
    }

    [Theory]
    [InlineData("{\"status\":\"OK\"}")]
    [InlineData("\"x\"")]
    [InlineData("1")]
    public async Task SmartSms_ResponsesThatIsNotAnArray_IsAMessageException(string responses)
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, "{\"data\":{\"status\":\"OK\",\"responses\":" + responses + "}}");

        var ex = await Assert.ThrowsAsync<MessageException>(() => Smart(handler).SendText(new[] { "+1" }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SSG_SEND_ERROR", ex.Code);
    }

    [Fact]
    public async Task SmartSms_FailureFirstThenOk_IsAPartialSuccess_WithTheOkId()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK,
            "{\"data\":{\"status\":\"OK\",\"responses\":[{\"status\":\"ERROR\",\"error\":\"invalid number\"},{\"messageid\":\"b\",\"status\":\"OK\"}]}}");

        var result = await Smart(handler).SendText(new[] { "+1", "+2" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(1, Convert.ToInt32(result.Properties["failed"]));
        Assert.Equal(new[] { "b" }, (string[])result.IdentifierToken);
    }

    [Fact]
    public async Task SmartSms_TopLevelOkAndOneAnswerFailedOfTwo_IsASuccess_WithTheFailedCountOfOne()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK,
            "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"a\",\"status\":\"OK\"},{\"status\":\"ERROR\",\"error\":\"invalid number\"}]}}");

        var result = await Smart(handler).SendText(new[] { "+1", "+2" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(1, Convert.ToInt32(result.Properties["failed"]));
        Assert.Equal(new[] { "a" }, (string[])result.IdentifierToken);
    }

    [Fact]
    public async Task SmartSms_TopLevelOkAndAllAnswersOk_HasNoFailures()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK,
            "{\"data\":{\"status\":\"OK\",\"responses\":[{\"messageid\":\"m1\",\"status\":\"OK\"}]}}");

        var result = await Smart(handler).SendText(new[] { "+1" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(0, Convert.ToInt32(result.Properties["failed"]));
    }

    [Fact]
    public async Task SmartSms_TopLevelOkWithNoAnswers_StaysASuccess()
    {
        var handler = new RecordedHttpMessageHandler().Respond(HttpStatusCode.OK, "{\"data\":{\"status\":\"OK\"}}");

        var result = await Smart(handler).SendText(new[] { "+1" }, "hi");

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Smtp_FailedSend_CarriesASanitisedMessageException_NotARawException()
    {
        var client = new SmtpEmailMessagingClient(NullLogger<SmtpEmailMessagingClient>.Instance, Options.Create(new EmailConfiguration { FromEmail = "from@example.test" }));

        var result = await client.SendEmail(new System.Net.Mail.MailAddress("from@example.test"), new[] { new System.Net.Mail.MailAddress("secret.person@example.test") },
            null!, null!, "s", "b", false, null!, TabTabGo.Messaging.Enums.MessagePriority.Normal);

        Assert.False(result.Succeeded);
        var error = Assert.IsType<MessageException>(result.Exception);
        Assert.DoesNotContain("secret.person", error.ToString());
        Assert.DoesNotContain("   at ", error.Detail);
    }

    [Fact]
    public async Task AzureQueue_AddToQueue_LogsNoPayloadText()
    {
        var client = new Mock<QueueClient>();
        client.Setup(c => c.CreateIfNotExistsAsync(It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Mock.Of<Response>());
        client.Setup(c => c.Exists(It.IsAny<CancellationToken>())).Returns(Response.FromValue(true, Mock.Of<Response>()));
        client.Setup(c => c.SendMessageAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Response.FromValue(QueuesModelFactory.SendReceipt("id", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "r", DateTimeOffset.UtcNow), Mock.Of<Response>()));
        var logger = new CapturingLogger<AzureStorageQueueManager>();
        var manager = new AzureStorageQueueManager(Options.Create(new AzureStorageConfiguration { ConnectionString = "UseDevelopmentStorage=true" }), logger, (_, _) => client.Object);

        await manager.AddToQueue(new PayloadWithText("alice@example.test one-time 482913"), "orders");

        Assert.NotEmpty(logger.Entries);
        Assert.DoesNotContain("alice", logger.Text);
        Assert.DoesNotContain("482913", logger.Text);
        Assert.DoesNotContain("PayloadWithText", logger.Text);
        Assert.Contains("orders", logger.Text);
        Assert.Contains("added to queue", logger.Text);
    }

    private sealed class PayloadWithText
    {
        private readonly string _text;

        public PayloadWithText(string text) => _text = text;

        public string Text => _text;

        public override string ToString() => _text;
    }
}
