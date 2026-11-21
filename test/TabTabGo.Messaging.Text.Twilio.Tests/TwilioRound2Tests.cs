using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text.Twilio;
using Twilio.Clients;
using Twilio.Http;

namespace TabTabGo.Messaging.Text.Twilio.Tests;

/// <summary>Round-2 fixes of the Twilio clients: one shared HTTP transport, a WhatsApp sender option, a logger of its own.</summary>
public class TwilioRound2Tests : OfflineTest
{
    private static System.Net.Http.HttpClient Underlying(TwilioRestClient client)
    {
        var field = typeof(SystemNetHttpClient).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .First(f => f.FieldType == typeof(System.Net.Http.HttpClient));
        return (System.Net.Http.HttpClient)field.GetValue(client.HttpClient)!;
    }

    private static void Configure(TwilioConfiguration o)
    {
        o.AccountsId = "ACtest1";
        o.AuthToken = "value-1";
        o.SenderId = "+10000000000";
    }

    [Fact]
    public void TwoScopes_ShareOneHttpClient_ForSmsAndWhatsApp()
    {
        using var provider = DiHelper.Provider(s =>
        {
            s.AddTabTabGoTwilioSms(Configure);
            s.AddTabTabGoTwilioWhatsApp(Configure);
        });

        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var sms1 = (TwilioRestClient)first.ServiceProvider.GetRequiredService<TwilioSmsMessagingClient>().RestClient;
        var sms2 = (TwilioRestClient)second.ServiceProvider.GetRequiredService<TwilioSmsMessagingClient>().RestClient;
        var wa1 = (TwilioRestClient)first.ServiceProvider.GetRequiredService<TwilioWhatsAppMessagingClient>().RestClient;

        Assert.NotSame(sms1, sms2);
        // One pooled System.Net.Http.HttpClient for the process...
        Assert.Same(TwilioRestClientFactory.SharedClient, Underlying(sms1));
        Assert.Same(Underlying(sms1), Underlying(sms2));
        Assert.Same(Underlying(sms1), Underlying(wa1));
        // ...but never one Twilio wrapper: it keeps LastRequest / LastResponse (credentials, number, body).
        Assert.NotSame(sms1.HttpClient, sms2.HttpClient);
        Assert.NotSame(sms1.HttpClient, wa1.HttpClient);
    }

    [Fact]
    public void PublicConstructors_UseTheSharedTransportToo()
    {
        var options = Options.Create(new TwilioConfiguration { AccountsId = "AC1", AuthToken = "v", SenderId = "+1" });

        var a = (TwilioRestClient)new TwilioSmsMessagingClient(options, NullLogger<TwilioSmsMessagingClient>.Instance).RestClient;
        var b = (TwilioRestClient)new TwilioWhatsAppMessagingClient(options, NullLogger<TwilioSmsMessagingClient>.Instance).RestClient;

        Assert.Same(Underlying(a), Underlying(b));
        Assert.NotSame(a.HttpClient, b.HttpClient);
    }

    private static (Mock<ITwilioRestClient> Client, List<Request> Seen) Rest()
    {
        var seen = new List<Request>();
        var client = new Mock<ITwilioRestClient>();
        client.SetupGet(c => c.AccountSid).Returns("ACtest1");
        client.Setup(c => c.RequestAsync(It.IsAny<Request>())).ReturnsAsync((Request r) =>
        {
            seen.Add(r);
            return new Response(HttpStatusCode.Created, "{\"sid\":\"SM1\",\"status\":\"queued\",\"error_code\":null}");
        });
        return (client, seen);
    }

    private static string? From(Request request) => request.PostParams.FirstOrDefault(p => p.Key == "From").Value;

    [Theory]
    [InlineData("+15550001", "+10000000000", "whatsapp:+15550001")]
    [InlineData(null, "+10000000000", "whatsapp:+10000000000")]
    [InlineData("  ", "+10000000000", "whatsapp:+10000000000")]
    public async Task WhatsApp_SenderIsWhatsAppSenderId_FallingBackToSenderId(string? whatsApp, string sender, string expected)
    {
        var (rest, seen) = Rest();
        var options = Options.Create(new TwilioConfiguration { AccountsId = "ACtest1", AuthToken = "v", SenderId = sender, WhatsAppSenderId = whatsApp });
        var client = new TwilioWhatsAppMessagingClient(options, NullLogger<BaseTextMessagingClient>.Instance, null, rest.Object);

        await client.SendText(new[] { "+971501234567" }, "hi");

        Assert.Equal(expected, From(Assert.Single(seen)));
    }

    [Fact]
    public async Task WhatsApp_ExplicitFromWins()
    {
        var (rest, seen) = Rest();
        var options = Options.Create(new TwilioConfiguration { AccountsId = "ACtest1", AuthToken = "v", SenderId = "+1", WhatsAppSenderId = "+2" });
        var client = new TwilioWhatsAppMessagingClient(options, NullLogger<BaseTextMessagingClient>.Instance, null, rest.Object);

        await client.SendText(new[] { "+971501234567" }, "hi", from: "+3");

        Assert.Equal("whatsapp:+3", From(Assert.Single(seen)));
    }

    [Fact]
    public async Task WhatsAppOnly_WithWhatsAppSenderIdAlone_PassesStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoTwilioWhatsApp(o =>
        {
            o.AccountsId = "AC1";
            o.AuthToken = "v";
            o.WhatsAppSenderId = "+1555";
        }));

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
    }

    [Fact]
    public async Task SmsOnly_WithWhatsAppSenderIdAlone_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoTwilioSms(o =>
        {
            o.AccountsId = "AC1";
            o.AuthToken = "v";
            o.WhatsAppSenderId = "+1555";
        }));

        Assert.NotEmpty(await DiHelper.StartupFailuresAsync(provider));
    }

    private sealed class CategoryLoggerProvider : ILoggerProvider
    {
        public List<string> Categories { get; } = new();

        public ILogger CreateLogger(string categoryName)
        {
            Categories.Add(categoryName);
            return NullLogger.Instance;
        }

        public void Dispose()
        {
        }
    }

    [Fact]
    public void WhatsApp_ResolvedFromTheContainer_LogsUnderItsOwnCategory()
    {
        var categories = new CategoryLoggerProvider();
        using var provider = DiHelper.Provider(s =>
        {
            s.AddLogging(b => b.AddProvider(categories));
            s.AddTabTabGoTwilioWhatsApp(Configure);
        });
        using var scope = provider.CreateScope();

        _ = scope.ServiceProvider.GetRequiredService<TwilioWhatsAppMessagingClient>();

        Assert.Contains(typeof(TwilioWhatsAppMessagingClient).FullName, categories.Categories);
    }
}
