using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.Email.SendGrid;
using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.Notification.Expo;
using TabTabGo.Messaging.TestKit;
using TabTabGo.Messaging.Text;
using TabTabGo.Messaging.Text.SmartSmsGateway;
using TabTabGo.Messaging.Text.Twilio;

namespace TabTabGo.Messaging.Tests;

/// <summary>Types that gained a second public constructor on v10 still resolve by type, with and without the optional services (the 8.x registration shape).</summary>
public class ConstructorShapeDiTests : OfflineTest
{
    private static ServiceProvider Provider(Action<IServiceCollection> register, bool factory, bool service)
    {
        return DiHelper.Provider(s =>
        {
            s.Configure<EmailConfiguration>(o => { o.Server = "h"; });
            s.Configure<SendGridConfiguration>(o => o.ApiKey = "k");
            s.Configure<SmartSmsGatewayConfiguration>(o => o.RequestUrl = "https://x.example.test");
            s.Configure<TwilioConfiguration>(o => o.AccountsId = "AC");
            s.Configure<ExpoConfiguration>(_ => { });
            if (factory) s.AddHttpClient();
            if (service)
            {
                s.AddSingleton<IMessageService<EmailMessage>, TabTabGo.Messaging.TestKit.RecordingMessageService<EmailMessage>>();
                s.AddSingleton<IMessageService<TextMessage>, TabTabGo.Messaging.TestKit.RecordingMessageService<TextMessage>>();
            }

            register(s);
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void EveryClient_ResolvesByType(bool factory, bool service)
    {
        using var provider = Provider(s =>
        {
            s.AddScoped<SmtpEmailMessagingClient>();
            s.AddScoped<ImapEmailMessagingClient>();
            s.AddScoped<SendGridEmailMessagingClient>();
            s.AddScoped<SmartSmsGatewayMessagingClient>();
            s.AddScoped<TwilioSmsMessagingClient>();
            s.AddScoped<TwilioWhatsAppMessagingClient>();
            s.AddSingleton<ExpoNotificationProvider>();
        }, factory, service);
        using var scope = provider.CreateScope();

        foreach (var type in new[]
                 {
                     typeof(SmtpEmailMessagingClient), typeof(ImapEmailMessagingClient), typeof(SendGridEmailMessagingClient), typeof(SmartSmsGatewayMessagingClient),
                     typeof(TwilioSmsMessagingClient), typeof(TwilioWhatsAppMessagingClient), typeof(ExpoNotificationProvider),
                 })
        {
            Assert.NotNull(scope.ServiceProvider.GetRequiredService(type));
        }
    }
}
