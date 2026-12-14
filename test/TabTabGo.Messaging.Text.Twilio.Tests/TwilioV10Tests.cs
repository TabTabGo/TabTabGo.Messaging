using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text.Twilio;
using Twilio.Clients;
using Twilio.Http;

namespace TabTabGo.Messaging.Text.Twilio.Tests;

/// <summary>Twilio fixes MSG-46..MSG-49 and the unwrapped, sanitised failure of <c>SendText</c>.</summary>
public class TwilioV10Tests : OfflineTest
{
    private const string Number = "+971501234567";

    private sealed class FakeTwilioHttp : global::Twilio.Http.HttpClient
    {
        public List<(string Account, string To)> Seen { get; } = new();
        public Func<Request, Response>? Behaviour { get; set; }

        public override Response MakeRequest(Request request) => throw new NotSupportedException();

        public override Task<Response> MakeRequestAsync(Request request)
        {
            var to = request.PostParams.FirstOrDefault(p => p.Key == "To").Value;
            lock (Seen)
            {
                Seen.Add((request.Username, to));
            }

            return Task.FromResult(Behaviour?.Invoke(request) ?? new Response(HttpStatusCode.Created,
                $"{{\"sid\":\"SM{request.Username}\",\"status\":\"queued\",\"to\":\"{to}\",\"error_code\":null}}"));
        }
    }

    private static TwilioConfiguration Config(string account = "ACtest1", string sender = "+10000000000", string? service = null) =>
        new() { AccountsId = account, AuthToken = "value-" + account, SenderId = sender, MessagingServiceSid = service };

    private static (Mock<ITwilioRestClient> Client, List<Request> Seen) Rest(Func<Request, Response>? answer = null)
    {
        var seen = new List<Request>();
        var client = new Mock<ITwilioRestClient>();
        client.SetupGet(c => c.AccountSid).Returns("ACtest1");
        var counter = 0;
        client.Setup(c => c.RequestAsync(It.IsAny<Request>())).ReturnsAsync((Request r) =>
        {
            lock (seen)
            {
                seen.Add(r);
            }

            return answer?.Invoke(r) ?? new Response(HttpStatusCode.Created, $"{{\"sid\":\"SM{Interlocked.Increment(ref counter)}\",\"status\":\"queued\",\"error_code\":null}}");
        });
        return (client, seen);
    }

    private static TwilioSmsMessagingClient Sms(Mock<ITwilioRestClient> rest, TwilioConfiguration? config = null, CapturingLogger<TwilioSmsMessagingClient>? log = null) =>
        new(Options.Create(config ?? Config()), log ?? new CapturingLogger<TwilioSmsMessagingClient>(), null, rest.Object);

    [Fact]
    public async Task TwoAccounts_InParallel_UseOwnCredentials()
    {
        var http = new FakeTwilioHttp();
        Func<TwilioConfiguration, ITwilioRestClient> factory = c => new TwilioRestClient(c.AccountsId, c.AuthToken, httpClient: http);
        var a = new TwilioSmsMessagingClient(Options.Create(Config("ACaaaa")), NullLogger<TwilioSmsMessagingClient>.Instance, null, factory);
        var b = new TwilioSmsMessagingClient(Options.Create(Config("ACbbbb")), NullLogger<TwilioSmsMessagingClient>.Instance, null, factory);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => (i % 2 == 0 ? a : b).SendText(new[] { $"+1555000{i:D4}" }, "hi")));

        Assert.Equal(10, http.Seen.Count(s => s.Account == "ACaaaa"));
        Assert.Equal(10, http.Seen.Count(s => s.Account == "ACbbbb"));
    }

    [Fact]
    public async Task TwoClients_DoNotTouchTheProcessGlobalTwilioClient()
    {
        var http = new FakeTwilioHttp();
        var client = new TwilioSmsMessagingClient(Options.Create(Config("ACcccc")), NullLogger<TwilioSmsMessagingClient>.Instance, null,
            c => new TwilioRestClient(c.AccountsId, c.AuthToken, httpClient: http));

        await client.SendText(new[] { "+15550000001" }, "hi");

        Assert.Throws<global::Twilio.Exceptions.AuthenticationException>(() => global::Twilio.TwilioClient.GetRestClient());
    }

    [Fact]
    public async Task SendText_OneRecipientFails_ReportsPartial()
    {
        var (rest, _) = Rest(r =>
        {
            var to = r.PostParams.First(p => p.Key == "To").Value;
            var failed = to.EndsWith("2", StringComparison.Ordinal);
            return new Response(HttpStatusCode.Created,
                $"{{\"sid\":\"SM{to[^1]}\",\"status\":\"{(failed ? "failed" : "queued")}\",\"error_code\":{(failed ? "30003" : "null")},\"error_message\":null}}");
        });

        var result = await Sms(rest).SendText(new[] { "+15550000001", "+15550000002", "+15550000003" }, "hi");

        Assert.True(result.Succeeded);
        Assert.Equal(new[] { "SM1", "SM3" }, ((string[])result.IdentifierToken!).OrderBy(x => x));
        Assert.Equal(1, Convert.ToInt32(result.Properties!["failed"]));
    }

    [Fact]
    public async Task SendText_AllRecipientsFail_Throws_WithTheProviderCode()
    {
        var (rest, _) = Rest(_ => new Response(HttpStatusCode.Created, "{\"sid\":\"SM9\",\"status\":\"failed\",\"error_code\":30003,\"error_message\":\"Unreachable\"}"));

        var ex = await Assert.ThrowsAsync<MessageException>(() => Sms(rest).SendText(new[] { Number }, "Your code is 482913"));

        Assert.Equal("TWILIO_30003", ex.Code);
        Assert.DoesNotContain("971501234567", ex.ToString());
        Assert.DoesNotContain("482913", ex.ToString());
    }

    [Fact]
    public async Task SendText_ProviderThrows_IsASanitisedMessageException_NotAnAggregate()
    {
        var (rest, _) = Rest(_ => throw new global::Twilio.Exceptions.ApiException(21211, 400, $"The 'To' number {Number} is not a valid phone number", string.Empty));

        var ex = await Assert.ThrowsAsync<MessageException>(() => Sms(rest).SendText(new[] { Number }, "Your code is 482913"));

        Assert.Equal("TWILIO_21211", ex.Code);
        Assert.DoesNotContain("971501234567", ex.Message + ex.Detail + ex.ToString());
        Assert.DoesNotContain("482913", ex.Message + ex.Detail + ex.ToString());
    }

    [Fact]
    public async Task SendText_TransportFailure_IsAMessageException_WithTheTextSendCode()
    {
        var (rest, _) = Rest(_ => throw new HttpRequestException($"connection to host-internal-name for {Number} refused"));

        var ex = await Assert.ThrowsAsync<MessageException>(() => Sms(rest).SendText(new[] { Number }, "hi"));

        Assert.Equal("MESSAGING_TEXT_SEND_FAILED", ex.Code);
        Assert.DoesNotContain("971501234567", ex.ToString());
        Assert.DoesNotContain("host-internal-name", ex.ToString()); // provider text is never copied, only the exception type
    }

    [Fact]
    public async Task SendText_Cancelled_Cancels()
    {
        var (rest, _) = Rest();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Sms(rest).SendText(new[] { Number }, "hi", cancellationToken: cts.Token));
    }

    [Fact]
    public async Task SendText_From_And_MessagingServiceSid()
    {
        var (rest, seen) = Rest();

        await Sms(rest).SendText(new[] { Number }, "hi", from: "+19998887777");
        await Sms(rest, Config(service: "MGsvc")).SendText(new[] { Number }, "hi", from: "+19998887777");

        Assert.Contains(seen[0].PostParams, p => p.Key == "From" && p.Value == "+19998887777");
        Assert.Contains(seen[1].PostParams, p => p.Key == "MessagingServiceSid" && p.Value == "MGsvc");
        Assert.DoesNotContain(seen[1].PostParams, p => p.Key == "From");
    }

    [Fact]
    public async Task WhatsApp_MessagingServiceSid_Used()
    {
        var (rest, seen) = Rest();
        var client = new TwilioWhatsAppMessagingClient(Options.Create(Config(service: "MGsvc")), new CapturingLogger<TwilioSmsMessagingClient>(), null, rest.Object);

        await client.SendText(new[] { Number }, "hi");

        Assert.Contains(seen[0].PostParams, p => p.Key == "MessagingServiceSid" && p.Value == "MGsvc");
        Assert.Contains(seen[0].PostParams, p => p.Key == "To" && p.Value == "whatsapp:" + Number);
    }

    [Fact]
    public async Task WhatsApp_ProviderThrows_IsASanitisedMessageException()
    {
        var (rest, _) = Rest(_ => throw new global::Twilio.Exceptions.ApiException(63016, 400, $"Number {Number} is not on WhatsApp", string.Empty));
        var client = new TwilioWhatsAppMessagingClient(Options.Create(Config()), new CapturingLogger<TwilioSmsMessagingClient>(), null, rest.Object);

        var ex = await Assert.ThrowsAsync<MessageException>(() => client.SendText(new[] { Number }, "hi"));

        Assert.Equal("TWILIO_63016", ex.Code);
        Assert.DoesNotContain("971501234567", ex.ToString());
    }

    [Fact]
    public async Task Failure_LogsNoNumberAndNoBody()
    {
        var log = new CapturingLogger<TwilioSmsMessagingClient>();
        var (rest, _) = Rest(_ => throw new global::Twilio.Exceptions.ApiException(21211, 400, $"bad {Number}", string.Empty));

        await Assert.ThrowsAsync<MessageException>(() => Sms(rest, log: log).SendText(new[] { Number }, "Your code is 482913"));

        Assert.DoesNotContain("971501234567", log.Text);
        Assert.DoesNotContain("482913", log.Text);
    }

    private static string Param(Request request, string name)
    {
        foreach (var (field, value) in request.PostParams)
        {
            if (field == name)
            {
                return value;
            }
        }

        return string.Empty;
    }

    [Theory]
    [InlineData("+10000000000", "whatsapp:+10000000000")]
    [InlineData("whatsapp:+10000000000", "whatsapp:+10000000000")]
    [InlineData("WhatsApp:+10000000000", "whatsapp:+10000000000")]
    [InlineData("WHATSAPP:+10000000000", "whatsapp:+10000000000")]
    public async Task WhatsApp_Prefix_IsAddedOnlyWhenMissing_ForSenderAndRecipient(string sender, string expectedFrom)
    {
        var (rest, seen) = Rest();
        var client = new TwilioWhatsAppMessagingClient(Options.Create(Config(sender: sender)), new CapturingLogger<TwilioSmsMessagingClient>(), null, rest.Object);

        await client.SendText(new[] { "whatsapp:" + Number, "+15550100" }, "hi");

        Assert.Equal(2, seen.Count);
        Assert.All(seen, r => Assert.Equal(expectedFrom, Param(r, "From")));
        Assert.Equal(new[] { "whatsapp:+15550100", "whatsapp:" + Number }.OrderBy(x => x), seen.Select(r => Param(r, "To")).OrderBy(x => x));
    }

    [Fact]
    public async Task Send_FailedWithoutAnErrorCode_UsesTheUnknownCode_NotABareTwilioPrefix()
    {
        var (rest, _) = Rest(r => new Response(HttpStatusCode.Created, "{\"sid\":\"SM1\",\"status\":\"failed\",\"error_code\":null,\"error_message\":null}"));

        var ex = await Assert.ThrowsAsync<MessageException>(() => Sms(rest).SendText(new[] { Number }, "hi"));

        Assert.Equal("TWILIO_UNKNOWN", ex.Code);
    }
}
