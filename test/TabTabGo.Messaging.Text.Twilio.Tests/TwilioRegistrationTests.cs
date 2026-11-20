using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.Text.Twilio;

namespace TabTabGo.Messaging.Text.Twilio.Tests;

/// <summary>FR-17: <c>AddTabTabGoTwilioSms</c> and <c>AddTabTabGoTwilioWhatsApp</c>.</summary>
public class TwilioRegistrationTests : OfflineTest
{
    private static readonly (string, string?)[] Valid = { ("AccountsId", "ACtest"), ("AuthToken", "value"), ("SenderId", "+10000000000") };

    [Fact]
    public void AddTabTabGoTwilioSms_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoTwilioSms(DiHelper.Section(Valid)));
        using var scope = provider.CreateScope();

        Assert.Empty(DiHelper.StartupFailures(provider));
        Assert.IsType<TwilioSmsMessagingClient>(scope.ServiceProvider.GetRequiredService<ITextMessagingClient>());
    }

    [Fact]
    public void AddTabTabGoTwilioWhatsApp_Action_RegistersTheClient()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoTwilioWhatsApp(o => { o.AccountsId = "AC"; o.AuthToken = "v"; o.MessagingServiceSid = "MG"; }));
        using var scope = provider.CreateScope();

        Assert.Empty(DiHelper.StartupFailures(provider));
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TwilioWhatsAppMessagingClient>());
    }

    [Theory]
    [InlineData("AccountsId")]
    [InlineData("AuthToken")]
    public void MissingCredential_FailsStartupValidation(string missing)
    {
        var items = Valid.Where(v => v.Item1 != missing).ToArray();
        using var provider = DiHelper.Provider(s => s.AddTabTabGoTwilioSms(DiHelper.Section(items)));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains(missing));
    }

    [Fact]
    public void NeitherSenderNorMessagingService_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoTwilioSms(DiHelper.Section(("AccountsId", "AC"), ("AuthToken", "v"))));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("SenderId") && f.Contains("MessagingServiceSid"));
    }
}
