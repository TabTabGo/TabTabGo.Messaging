using System.Net.Mail;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using Moq;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.Smtp.Tests;

/// <summary>
/// Spec rev 25, R111: the default <see cref="SmtpClientFactory"/> and the two SendEmail overloads the unit tier did not reach,
/// over a mocked <see cref="ISmtpClient"/>; no socket is opened.
/// </summary>
public class SmtpMethodCoverageTests : OfflineTest
{
    private sealed class Rig : ISmtpClientFactory
    {
        public Mock<ISmtpClient> Client { get; } = new();
        public List<MimeMessage> Sent { get; } = new();
        public List<SecureSocketOptions> Security { get; } = new();

        public Rig()
        {
            Client.Setup(c => c.ConnectAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()))
                .Callback((string _, int _, SecureSocketOptions options, CancellationToken _) => Security.Add(options))
                .Returns(Task.CompletedTask);
            Client.Setup(c => c.AuthenticateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            Func<ISendRequest, Task<SendResult>> send = request =>
            {
                using var copy = new MemoryStream();
                request.Message.WriteTo(copy); // the client disposes its message after the send: keep a copy to inspect
                copy.Position = 0;
                Sent.Add(MimeMessage.Load(copy));
                return Task.FromResult<SendResult>(null!);
            };
            Client.Setup(c => c.SendAsync(It.IsAny<FormatOptions>(), It.IsAny<ISendRequest>(), It.IsAny<CancellationToken>()))
                .Returns((FormatOptions _, ISendRequest r, CancellationToken _) => send(r));
            Client.Setup(c => c.SendAsync(It.IsAny<ISendRequest>(), It.IsAny<CancellationToken>()))
                .Returns((ISendRequest r, CancellationToken _) => send(r));
            Client.Setup(c => c.DisconnectAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        public ISmtpClient Create() => Client.Object;
    }

    private static SmtpEmailMessagingClient Client(Rig rig, bool enableSsl) =>
        new(new CapturingLogger<SmtpEmailMessagingClient>(),
            Options.Create(new EmailConfiguration { Server = "smtp.example.test", ServerPort = 587, EnableSSL = enableSsl, FromEmail = "from@example.test" }),
            null, rig);

    [Fact]
    public void SmtpClientFactory_Create_ReturnsAnUnconnectedMailKitClient()
    {
        using var client = new SmtpClientFactory().Create();

        Assert.IsType<MailKit.Net.Smtp.SmtpClient>(client);
        Assert.False(client.IsConnected);
    }

    [Fact]
    public async Task SendEmail_MailAddressesSubjectAndBody_SendsWithTheConfiguredSsl()
    {
        var rig = new Rig();

        var result = await Client(rig, enableSsl: true).SendEmail(new MailAddress("from@example.test"),
            new[] { new MailAddress("to@example.test") }, "Short", "body", false);

        Assert.True(result.Succeeded);
        Assert.Equal("Short", Assert.Single(rig.Sent).Subject);
        Assert.Equal(SecureSocketOptions.StartTls, Assert.Single(rig.Security));
    }

    [Fact]
    public async Task SendEmail_Strings_SendsToEveryRecipientWithTheConfiguredSsl()
    {
        var rig = new Rig();

        var result = await Client(rig, enableSsl: false).SendEmail("from@example.test", new[] { "to@example.test" },
            new[] { "cc@example.test" }, new[] { "bcc@example.test" }, "Strings", "body", false, null);

        Assert.True(result.Succeeded);
        var mime = Assert.Single(rig.Sent);
        Assert.Equal("Strings", mime.Subject);
        Assert.Equal("cc@example.test", mime.Cc.Mailboxes.Single().Address);
        Assert.Equal("bcc@example.test", mime.Bcc.Mailboxes.Single().Address);
        Assert.Equal(SecureSocketOptions.None, Assert.Single(rig.Security));
    }
}
