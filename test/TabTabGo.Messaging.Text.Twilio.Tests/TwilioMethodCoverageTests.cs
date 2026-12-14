using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text.Twilio;

namespace TabTabGo.Messaging.Text.Twilio.Tests;

/// <summary>Spec rev 25, R111: the WhatsApp registration from a configuration section and the three-argument public constructor.</summary>
public class TwilioMethodCoverageTests : OfflineTest
{
    [Fact]
    public void AddTabTabGoTwilioWhatsApp_Section_ResolvesTheClient()
    {
        var section = DiHelper.Section(("AccountsId", "ACtest"), ("AuthToken", "value"), ("WhatsAppSenderId", "+10000000000"));
        using var provider = DiHelper.Provider(s => s.AddTabTabGoTwilioWhatsApp(section));
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TwilioWhatsAppMessagingClient>());
        Assert.Equal("+10000000000", scope.ServiceProvider.GetRequiredService<IOptions<TwilioConfiguration>>().Value.WhatsAppSenderId);
    }

    [Fact]
    public void TwilioWhatsAppMessagingClient_ThreeArgumentConstructor_CreatesTheRestClientLazily_ForTheConfiguredAccount()
    {
        var client = new TwilioWhatsAppMessagingClient(
            Options.Create(new TwilioConfiguration { AccountsId = "ACtest", AuthToken = "value", WhatsAppSenderId = "+10000000000" }),
            NullLogger<TwilioSmsMessagingClient>.Instance, null);
        var lazy = (Lazy<global::Twilio.Clients.ITwilioRestClient>)typeof(TwilioWhatsAppMessagingClient)
            .GetField("_restClient", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(client)!;

        Assert.False(lazy.IsValueCreated);
        Assert.Equal("ACtest", client.RestClient.AccountSid);
        Assert.True(lazy.IsValueCreated);
    }
}
