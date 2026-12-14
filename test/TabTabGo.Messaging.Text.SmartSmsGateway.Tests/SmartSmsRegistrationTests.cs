using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.Text.SmartSmsGateway;

namespace TabTabGo.Messaging.Text.SmartSmsGateway.Tests;

/// <summary>FR-17: <c>AddTabTabGoSmartSmsGateway</c>.</summary>
public class SmartSmsRegistrationTests : OfflineTest
{
    [Fact]
    public void AddTabTabGoSmartSmsGateway_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(DiHelper.Section(("Username", "u"), ("Password", "p"), ("RequestUrl", "https://sms.example.test/send"), ("SenderId", "ALPHA"))));
        using var scope = provider.CreateScope();

        Assert.Empty(DiHelper.StartupFailures(provider));
        Assert.IsType<SmartSmsGatewayMessagingClient>(scope.ServiceProvider.GetRequiredService<ITextMessagingClient>());
        using var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(SmartSmsGatewayMessagingClient.HttpClientName);
        Assert.NotNull(http);
    }

    [Fact]
    public void AddTabTabGoSmartSmsGateway_Action_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(o => { o.Username = "u"; o.Password = "p"; o.RequestUrl = "https://sms.example.test/send"; }));

        Assert.Empty(DiHelper.StartupFailures(provider));
    }

    [Theory]
    [InlineData("Username")]
    [InlineData("Password")]
    [InlineData("RequestUrl")]
    public void MissingRequiredOption_FailsStartupValidation(string missing)
    {
        var all = new Dictionary<string, string?> { ["Username"] = "u", ["Password"] = "p", ["RequestUrl"] = "https://sms.example.test/send" };
        all.Remove(missing);
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(DiHelper.Section(all.Select(kv => (kv.Key, kv.Value)).ToArray())));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains(missing));
    }

    [Fact]
    public void RequestUrlThatIsNotAbsolute_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(o => { o.Username = "u"; o.Password = "p"; o.RequestUrl = "/send"; }));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("RequestUrl"));
    }
}
