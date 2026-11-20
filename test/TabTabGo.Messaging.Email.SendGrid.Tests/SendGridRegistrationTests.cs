using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.SendGrid;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.SendGrid.Tests;

/// <summary>FR-17: <c>AddTabTabGoSendGridEmail</c>.</summary>
public class SendGridRegistrationTests : OfflineTest
{
    [Fact]
    public async Task AddTabTabGoSendGridEmail_Section_RegistersAndValidates()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSendGridEmail(DiHelper.Section(("ApiKey", "value"), ("FromEmail", "from@example.test"))));
        using var scope = provider.CreateScope();

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.IsType<SendGridEmailMessagingClient>(scope.ServiceProvider.GetRequiredService<IEmailMessagingClient>());
    }

    [Fact]
    public async Task AddTabTabGoSendGridEmail_Action_RegistersTheNamedHttpClient()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSendGridEmail(o => o.ApiKey = "value"));

        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(SendGridEmailMessagingClient.HttpClientName);

        Assert.NotNull(client);
        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
    }

    [Fact]
    public async Task MissingApiKey_FailsStartupValidation_WithoutEchoingAValue()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoSendGridEmail(DiHelper.Section(("FromEmail", "from@example.test"))));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("ApiKey"));
    }
}
