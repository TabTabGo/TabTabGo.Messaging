using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Messaging.Notification;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Notification.Expo.Tests;

/// <summary>FR-17: <c>AddTabTabGoExpoNotifications</c>.</summary>
public class ExpoRegistrationTests : OfflineTest
{
    [Fact]
    public void AddTabTabGoExpoNotifications_Defaults_RegistersProviderAndManager()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoExpoNotifications(DiHelper.Section()));
        using var scope = provider.CreateScope();

        Assert.Empty(DiHelper.StartupFailures(provider));
        Assert.Contains(scope.ServiceProvider.GetServices<INotificationProvider>(), p => p is ExpoNotificationProvider);
        Assert.IsType<NotificationManager>(scope.ServiceProvider.GetRequiredService<INotificationMessaging>());
        using var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ExpoNotificationProvider.HttpClientName);
        Assert.NotNull(http);
    }

    [Fact]
    public void AddTabTabGoExpoNotifications_Action_Binds()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoExpoNotifications(o => o.MaxMessageSendPerRequest = 50));

        Assert.Empty(DiHelper.StartupFailures(provider));
        Assert.Equal(50, provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ExpoConfiguration>>().Value.MaxMessageSendPerRequest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void InvalidBatchSize_FailsStartupValidation(int size)
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoExpoNotifications(o => o.MaxMessageSendPerRequest = size));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("MaxMessageSendPerRequest"));
    }

    [Fact]
    public void PushUrlThatIsNotAbsolute_FailsStartupValidation()
    {
        using var provider = DiHelper.Provider(s => s.AddTabTabGoExpoNotifications(o => o.PushUrl = "send"));

        Assert.Contains(DiHelper.StartupFailures(provider), f => f.Contains("PushUrl"));
    }
}
