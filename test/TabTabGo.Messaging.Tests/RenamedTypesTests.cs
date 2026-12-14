using System.Reflection;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

public class RenamedTypesTests : OfflineTest
{
    private static readonly string[] AssemblyNames =
    {
        "TabTabGo.Messaging", "TabTabGo.Messaging.Email", "TabTabGo.Messaging.Email.Smtp",
        "TabTabGo.Messaging.Email.Imap", "TabTabGo.Messaging.Email.SendGrid", "TabTabGo.Messaging.Text",
        "TabTabGo.Messaging.Text.Twilio", "TabTabGo.Messaging.Text.SmartSmsGateway", "TabTabGo.Messaging.Notification",
        "TabTabGo.Messaging.Notification.Expo", "TabTabGo.Messaging.Queue", "TabTabGo.Messaging.Queue.AzureStorage",
    };

    private static IEnumerable<Assembly> Load() => AssemblyNames.Select(Assembly.Load);

    [Fact]
    public void Assemblies_AreTheTwelveNewIds()
    {
        Assert.Equal(12, Load().Count());
        Assert.All(Load(), a => Assert.Equal(a.GetName().Name, a.GetName().Name!.Trim()));
    }

    [Fact]
    public void RenamedTypes_ExistUnderNewNamespaces()
    {
        var types = Load().SelectMany(a => a.GetExportedTypes()).Select(t => t.FullName!).ToHashSet();
        var expected = new[]
        {
            "TabTabGo.Messaging.Email.Smtp.SmtpEmailMessagingClient",
            "TabTabGo.Messaging.Email.Imap.ImapEmailMessagingClient",
            "TabTabGo.Messaging.Email.Imap.ImapEmailMessage",
            "TabTabGo.Messaging.Email.Imap.ImapAttachment",
            "TabTabGo.Messaging.Email.SendGrid.SendGridEmailMessagingClient",
            "TabTabGo.Messaging.Text.Twilio.TwilioSmsMessagingClient",
            "TabTabGo.Messaging.Text.Twilio.TwilioWhatsAppMessagingClient",
            "TabTabGo.Messaging.Text.SmartSmsGateway.SmartSmsGatewayMessagingClient",
            "TabTabGo.Messaging.Text.SmartSmsGateway.SmartSmsGatewayConfiguration",
            "TabTabGo.Messaging.Notification.Expo.ExpoNotificationProvider",
            "TabTabGo.Messaging.Queue.QueueException",
            "TabTabGo.Messaging.Models.Message", "TabTabGo.Messaging.IMessageClient`1", "TabTabGo.Messaging.IMessageService`1",
            "TabTabGo.Messaging.Email.IEmailMessagingClient", "TabTabGo.Messaging.Text.ITextMessagingClient",
            "TabTabGo.Messaging.Notification.INotificationMessaging", "TabTabGo.Messaging.Notification.INotificationProvider",
            "TabTabGo.Messaging.Queue.IQueueManager",
        };

        Assert.All(expected, name => Assert.Contains(name, types));
    }

    [Fact]
    public void OldTypeNames_AreGone()
    {
        var types = Load().SelectMany(a => a.GetExportedTypes()).Select(t => t.FullName!).ToList();
        var removed = new[]
        {
            "SMTPEmailMessagingClient", "Email.Imap.EmailMessagingClient", "Email.Imap.EmailMessage", "Email.Imap.Attachment",
            "Email.SendGrid.EmailMessagingClient", "Twilio.SmsMessagingClient", "Twilio.WhatsAppMessagingClient",
            "SmartSmsGateway.SmsMessagingClient", "SmartSmsGateway.Configuration", "Expo.NotificationService",
            "Notification.Configuration",
        };

        Assert.All(removed, name => Assert.DoesNotContain(types, t => t.EndsWith(name)));
    }

    [Fact]
    public void NoTypeOrReference_UsesTtgNamespace()
    {
        foreach (var assembly in Load())
        {
            Assert.All(assembly.GetExportedTypes(), t => Assert.False(t.Namespace!.StartsWith("TTG."), t.FullName));
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), r => r.Name!.StartsWith("TTG."));
        }
    }
}
