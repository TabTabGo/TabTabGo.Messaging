using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Notification.Expo.Tests;

/// <summary>FR-17: <c>AddTabTabGoExpoNotifications</c>.</summary>
public class ExpoRegistrationTests : OfflineTest
{
    [Fact]
    public async Task AddTabTabGoExpoNotifications_Defaults_RegistersProviderAndManager()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoExpoNotifications(DiHelper.Section()));
        using var scope = provider.CreateScope();

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.Contains(scope.ServiceProvider.GetServices<INotificationProvider>(), p => p is ExpoNotificationProvider);
        Assert.IsType<NotificationManager>(scope.ServiceProvider.GetRequiredService<INotificationMessaging>());
        using var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ExpoNotificationProvider.HttpClientName);
        Assert.NotNull(http);
    }

    [Fact]
    public async Task AddTabTabGoExpoNotifications_Action_Binds()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoExpoNotifications(o => o.MaxMessageSendPerRequest = 50));

        Assert.Empty(await DiHelper.StartupFailuresAsync(provider));
        Assert.Equal(50, provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ExpoConfiguration>>().Value.MaxMessageSendPerRequest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task InvalidBatchSize_FailsStartupValidation(int size)
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoExpoNotifications(o => o.MaxMessageSendPerRequest = size));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("MaxMessageSendPerRequest"));
    }

    [Fact]
    public async Task PushUrlThatIsNotAbsolute_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoExpoNotifications(o => o.PushUrl = "send"));

        Assert.Contains(await DiHelper.StartupFailuresAsync(provider), f => f.Contains("PushUrl"));
    }
}
