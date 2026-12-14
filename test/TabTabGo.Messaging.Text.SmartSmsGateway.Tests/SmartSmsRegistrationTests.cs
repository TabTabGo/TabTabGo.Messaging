using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.Text.SmartSmsGateway;

namespace TabTabGo.Messaging.Text.SmartSmsGateway.Tests;

/// <summary>FR-17: <c>AddTabTabGoSmartSmsGateway</c>.</summary>
public class SmartSmsRegistrationTests : OfflineTest
{
    [Fact]
    public async Task AddTabTabGoSmartSmsGateway_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(DiHelper.Section(("Username", "u"), ("Password", "p"), ("RequestUrl", "https://sms.example.test/send"), ("SenderId", "ALPHA"))));
        using var scope = provider.CreateScope();

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.IsType<SmartSmsGatewayMessagingClient>(scope.ServiceProvider.GetRequiredService<ITextMessagingClient>());
        using var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(SmartSmsGatewayMessagingClient.HttpClientName);
        Assert.NotNull(http);
    }

    [Fact]
    public async Task AddTabTabGoSmartSmsGateway_Action_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(o => { o.Username = "u"; o.Password = "p"; o.RequestUrl = "https://sms.example.test/send"; }));

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
    }

    [Theory]
    [InlineData("Username")]
    [InlineData("Password")]
    [InlineData("RequestUrl")]
    public async Task MissingRequiredOption_FailsStartupValidation(string missing)
    {
        var all = new Dictionary<string, string?> { ["Username"] = "u", ["Password"] = "p", ["RequestUrl"] = "https://sms.example.test/send" };
        all.Remove(missing);
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(DiHelper.Section(all.Select(kv => (kv.Key, kv.Value)).ToArray())));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains(missing));
    }

    [Fact]
    public async Task RequestUrlThatIsNotAbsolute_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSmartSmsGateway(o => { o.Username = "u"; o.Password = "p"; o.RequestUrl = "/send"; }));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("RequestUrl"));
    }
}
