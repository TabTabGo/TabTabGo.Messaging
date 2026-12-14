using System.Net.Mail;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using Moq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using MessagePriority = TabTabGo.Messaging.Enums.MessagePriority;

namespace TabTabGo.Messaging.Email.Smtp.Tests;

/// <summary>The MailKit SMTP transport (MSG-19..MSG-26, B10-6) over a mocked <see cref="ISmtpClient"/>; no socket is opened.</summary>
public class SmtpSendTests : OfflineTest
{
    private sealed class Rig : ISmtpClientFactory
    {
        public Mock<ISmtpClient> Client { get; } = new();
        public List<MimeMessage> Sent { get; } = new();
        public List<(string Host, int Port, SecureSocketOptions Options)> Connects { get; } = new();
        public List<(string User, string Password)> Authenticated { get; } = new();
        public List<CancellationToken> SendTokens { get; } = new();
        public int Created { get; private set; }
        public Func<Task>? SendBehaviour { get; set; }

        public Rig()
        {
            Client.Setup(c => c.ConnectAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()))
                .Callback((string h, int p, SecureSocketOptions o, CancellationToken t) => Connects.Add((h, p, o)))
                .Returns(Task.CompletedTask);
            Client.Setup(c => c.AuthenticateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback((string u, string p, CancellationToken t) => Authenticated.Add((u, p)))
                .Returns(Task.CompletedTask);
            Func<ISendRequest, CancellationToken, Task<SendResult>> send = (r, t) =>
            {
                using (var ms = new MemoryStream())
                {
                    r.Message.WriteTo(ms); // the client disposes its message after the send: keep a copy to inspect
                    ms.Position = 0;
                    Sent.Add(MimeMessage.Load(ms));
                }

                SendTokens.Add(t);
                t.ThrowIfCancellationRequested();
                return SendBehaviour is null ? Task.FromResult<SendResult>(null!) : SendBehaviour().ContinueWith(_ => (SendResult)null!);
            };
            Client.Setup(c => c.SendAsync(It.IsAny<FormatOptions>(), It.IsAny<ISendRequest>(), It.IsAny<CancellationToken>()))
                .Returns((FormatOptions f, ISendRequest r, CancellationToken t) => send(r, t));
            Client.Setup(c => c.SendAsync(It.IsAny<ISendRequest>(), It.IsAny<CancellationToken>()))
                .Returns((ISendRequest r, CancellationToken t) => send(r, t));
            Client.Setup(c => c.DisconnectAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        public ISmtpClient Create()
        {
            Created++;
            return Client.Object;
        }
    }

    private static SmtpEmailMessagingClient Client(Rig rig, EmailConfiguration? config = null, CapturingLogger<SmtpEmailMessagingClient>? logger = null) =>
        new(logger ?? new CapturingLogger<SmtpEmailMessagingClient>(),
            Options.Create(config ?? new EmailConfiguration { Server = "smtp.example.test", ServerPort = 587, EnableSSL = true, FromEmail = "from@example.test" }),
            null, rig);

    private static readonly MailAddress From = new("from@example.test", "From");
    private static readonly MailAddress[] To = { new("to@example.test") };

    private static Task<MessageResult> Send(SmtpEmailMessagingClient client, CancellationToken token = default) =>
        client.SendEmail(From, To, Array.Empty<MailAddress>(), Array.Empty<MailAddress>(), "subject", "body", false, null, MessagePriority.Normal, token);

    [Fact]
    public async Task Send_Succeeds_BuildsTheMimeMessage()
    {
        var rig = new Rig();

        var result = await Client(rig).SendEmail(From, To, new[] { new MailAddress("cc@example.test") }, new[] { new MailAddress("bcc@example.test") },
            "Hello", "<b>hi</b>", true, null, MessagePriority.High);

        Assert.True(result.Succeeded);
        var mime = Assert.Single(rig.Sent);
        Assert.Equal("Hello", mime.Subject);
        Assert.Equal("from@example.test", mime.From.Mailboxes.Single().Address);
        Assert.Equal("to@example.test", mime.To.Mailboxes.Single().Address);
        Assert.Equal("cc@example.test", mime.Cc.Mailboxes.Single().Address);
        Assert.Equal("bcc@example.test", mime.Bcc.Mailboxes.Single().Address);
        Assert.Equal("<b>hi</b>", mime.HtmlBody.TrimEnd());
        Assert.Null(mime.TextBody);
        Assert.Equal(MimeKit.MessagePriority.Urgent, mime.Priority);
    }

    [Fact]
    public async Task Send_DisplayNameWithQuotes_ArrivesUnescaped()
    {
        var rig = new Rig();
        const string name = "He said \"hi\"";

        await Client(rig).SendEmail(new MailAddress("from@example.test", name), new[] { new MailAddress("to@example.test", name) },
            Array.Empty<MailAddress>(), Array.Empty<MailAddress>(), "s", "b", false, null);

        var mime = Assert.Single(rig.Sent);
        Assert.Equal(name, mime.From.Mailboxes.Single().Name);
        Assert.Equal(name, mime.To.Mailboxes.Single().Name);
    }

    [Fact]
    public async Task Send_DisconnectFailsAfterTheRelayAccepted_StillSucceeds_AndLogsOnlyTheTypeName()
    {
        var rig = new Rig();
        rig.Client.Setup(c => c.DisconnectAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("QUIT dropped for secret.person@example.test"));
        var logger = new CapturingLogger<SmtpEmailMessagingClient>();

        var result = await Send(Client(rig, null, logger));

        Assert.True(result.Succeeded);
        Assert.Null(result.Exception);
        Assert.Single(rig.Sent);
        Assert.Contains("IOException", logger.Text);
        Assert.DoesNotContain("secret.person", logger.Text);
        rig.Client.Verify(c => c.Dispose(), Times.Once);
    }

    [Fact]
    public async Task Send_PlainText_HasATextBody()
    {
        var rig = new Rig();

        await Send(Client(rig));

        Assert.Equal("body", Assert.Single(rig.Sent).TextBody.TrimEnd());
    }

    [Fact]
    public async Task Send_ReplyToAndSender_AreSet()
    {
        var rig = new Rig();

        await Client(rig).SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "s", "b", false, null,
            new[] { "reply@example.test" }, "sender@example.test", MessagePriority.Low);

        var mime = Assert.Single(rig.Sent);
        Assert.Equal("reply@example.test", mime.ReplyTo.Mailboxes.Single().Address);
        Assert.Equal("sender@example.test", mime.Sender!.Address);
        Assert.Equal(MimeKit.MessagePriority.NonUrgent, mime.Priority);
    }

    [Fact]
    public async Task Send_UsesAFreshClientPerSend_AndDisposesIt()
    {
        var rig = new Rig();
        var client = Client(rig);

        await Send(client);
        await Send(client);

        Assert.Equal(2, rig.Created);
        rig.Client.Verify(c => c.Dispose(), Times.Exactly(2));
    }

    [Fact]
    public async Task Send_NoUserName_NoAuthenticate()
    {
        var rig = new Rig();

        await Send(Client(rig));

        Assert.Empty(rig.Authenticated);
    }

    [Fact]
    public async Task Send_WithUserName_Authenticates()
    {
        var rig = new Rig();
        var config = new EmailConfiguration { Server = "h", ServerPort = 587, UserName = "user", Password = "pw", FromEmail = "from@example.test" };

        await Send(Client(rig, config));

        Assert.Equal(("user", "pw"), Assert.Single(rig.Authenticated));
    }

    [Theory]
    [InlineData(465, true, EmailSecurity.Auto, SecureSocketOptions.SslOnConnect)]
    [InlineData(587, true, EmailSecurity.Auto, SecureSocketOptions.StartTls)]
    [InlineData(25, true, EmailSecurity.Auto, SecureSocketOptions.StartTls)]
    [InlineData(25, false, EmailSecurity.Auto, SecureSocketOptions.None)]
    [InlineData(2525, false, EmailSecurity.Auto, SecureSocketOptions.None)]
    [InlineData(25, true, EmailSecurity.None, SecureSocketOptions.None)]
    [InlineData(25, false, EmailSecurity.SslOnConnect, SecureSocketOptions.SslOnConnect)]
    [InlineData(465, true, EmailSecurity.StartTls, SecureSocketOptions.StartTls)]
    [InlineData(0, true, EmailSecurity.Auto, SecureSocketOptions.StartTls)]
    [InlineData(0, false, EmailSecurity.Auto, SecureSocketOptions.None)]
    public async Task Send_PortAndSecurityMatrix(int port, bool enableSsl, EmailSecurity security, SecureSocketOptions expected)
    {
        var rig = new Rig();
        var config = new EmailConfiguration { Server = "h", ServerPort = port, EnableSSL = enableSsl, Security = security, FromEmail = "from@example.test" };

        await Send(Client(rig, config));

        Assert.Equal(expected, Assert.Single(rig.Connects).Options);
    }

    [Theory]
    [InlineData(0, true, 587)]
    [InlineData(0, false, 25)]
    [InlineData(2525, true, 2525)]
    public async Task Send_DefaultPort_IsAppliedLocally_AndTheInstancePortIsNotMutated(int configured, bool ssl, int expected)
    {
        var rig = new Rig();
        var client = Client(rig, new EmailConfiguration { Server = "h", ServerPort = configured, EnableSSL = ssl, FromEmail = "from@example.test" });

        await Send(client);

        Assert.Equal(expected, Assert.Single(rig.Connects).Port);
        Assert.Equal(configured, client.Port);
    }

    [Fact]
    public async Task Send_SetsTheConfiguredTimeout()
    {
        var rig = new Rig();
        var config = new EmailConfiguration { Server = "h", ServerPort = 587, Timeout = TimeSpan.FromSeconds(7), FromEmail = "from@example.test" };

        await Send(Client(rig, config));

        rig.Client.VerifySet(c => c.Timeout = 7000);
    }

    [Fact]
    public async Task Send_StrictCertificatesByDefault()
    {
        var rig = new Rig();

        await Send(Client(rig));

        rig.Client.VerifySet(c => c.ServerCertificateValidationCallback = It.IsAny<System.Net.Security.RemoteCertificateValidationCallback>(), Times.Never);
    }

    [Fact]
    public async Task Send_AllowInvalidCertificates_SetsTheCallback_AndLogsAWarning()
    {
        var rig = new Rig();
        var logger = new CapturingLogger<SmtpEmailMessagingClient>();
        var config = new EmailConfiguration { Server = "h", ServerPort = 587, AllowInvalidCertificates = true, FromEmail = "from@example.test" };

        await Send(Client(rig, config, logger));

        rig.Client.VerifySet(c => c.ServerCertificateValidationCallback = It.IsAny<System.Net.Security.RemoteCertificateValidationCallback>(), Times.Once);
        Assert.Contains("Warning", logger.Text);
    }

    [Fact]
    public async Task Send_CancelledToken_Cancels()
    {
        var rig = new Rig();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Send(Client(rig), cts.Token));
    }

    [Fact]
    public async Task Send_PassesTheTokenToMailKit()
    {
        var rig = new Rig();
        using var cts = new CancellationTokenSource();

        await Send(Client(rig), cts.Token);

        Assert.Equal(cts.Token, Assert.Single(rig.SendTokens));
    }

    [Fact]
    public async Task Send_Fails_ResultHasErrorCodeButNoStackTraceOrAddress()
    {
        var rig = new Rig { SendBehaviour = () => throw new InvalidOperationException("550 rejected to@example.test") };
        var logger = new CapturingLogger<SmtpEmailMessagingClient>();

        var result = await Send(Client(rig, logger: logger));

        Assert.False(result.Succeeded);
        Assert.Equal("MESSAGING_EMAIL_SEND_FAILED", result.ErrorCode);
        Assert.DoesNotContain("example.test", result.ErrorMessage);
        Assert.DoesNotContain(" at ", result.ErrorMessage);
        Assert.IsType<MessageException>(result.Exception);
        Assert.DoesNotContain("to@example.test", logger.Text);
        Assert.DoesNotContain("subject", logger.Text);
    }

    [Fact]
    public async Task ConcurrentSends_CallbacksNotCrossed()
    {
        var gate = new TaskCompletionSource();
        var rig = new Rig { SendBehaviour = () => gate.Task };
        var client = Client(rig);
        var seenA = new List<object?>();
        var seenB = new List<object?>();

        var a = client.SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "s", "b", false, null, null!, null!, MessagePriority.Normal,
            r => seenA.Add(r.IdentifierToken), r => seenA.Add("error"), "A");
        var b = client.SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "s", "b", false, null, null!, null!, MessagePriority.Normal,
            r => seenB.Add(r.IdentifierToken), r => seenB.Add("error"), "B");
        gate.SetResult();
        await Task.WhenAll(a, b);

        Assert.Equal(new object?[] { "A" }, seenA);
        Assert.Equal(new object?[] { "B" }, seenB);
    }

    [Fact]
    public async Task SendWithCallbacks_FailureNoErrorCallback_SuccessNotInvoked()
    {
        var rig = new Rig { SendBehaviour = () => throw new InvalidOperationException("down") };
        var client = Client(rig);
        var successCalls = 0;

        var result = await client.SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "s", "b", false, null, null!, null!, MessagePriority.Normal,
            _ => successCalls++, null!, "id");

        Assert.False(result.Succeeded);
        Assert.Equal(0, successCalls);
    }

    [Fact]
    public async Task SendWithCallbacks_Failure_InvokesTheErrorCallback()
    {
        var rig = new Rig { SendBehaviour = () => throw new InvalidOperationException("down") };
        MessageResult? seen = null;

        await Client(rig).SendEmail("from@example.test", new[] { "to@example.test" }, null!, null!, "s", "b", false, null, null!, null!, MessagePriority.Normal,
            _ => { }, r => seen = r, "id");

        Assert.False(seen!.Succeeded);
        Assert.Equal("id", seen.IdentifierToken);
    }

    [Fact]
    public async Task Send_NonSeekableAttachment_Attached()
    {
        var rig = new Rig();
        var files = new List<KeyValuePair<string, Stream>> { new("report.pdf", new NonSeekableStream(new byte[] { 9, 8, 7 })) };

        await Client(rig).SendEmail(From, To, Array.Empty<MailAddress>(), Array.Empty<MailAddress>(), "s", "b", false, files);

        var attachment = Assert.Single(Assert.Single(rig.Sent).Attachments.OfType<MimePart>());
        Assert.Equal("report.pdf", attachment.FileName);
        Assert.Equal("application/pdf", attachment.ContentType.MimeType);
        using var ms = new MemoryStream();
        attachment.Content.DecodeTo(ms);
        Assert.Equal(new byte[] { 9, 8, 7 }, ms.ToArray());
    }

    [Fact]
    public async Task Send_SeekableAttachment_IsRewound()
    {
        var rig = new Rig();
        var stream = new MemoryStream(new byte[] { 1, 2, 3 }) { Position = 3 };

        await Client(rig).SendEmail(From, To, Array.Empty<MailAddress>(), Array.Empty<MailAddress>(), "s", "b", false,
            new List<KeyValuePair<string, Stream>> { new("a.bin", stream) });

        var attachment = Assert.Single(Assert.Single(rig.Sent).Attachments.OfType<MimePart>());
        using var ms = new MemoryStream();
        attachment.Content.DecodeTo(ms);
        Assert.Equal(3, ms.Length);
    }

    [Fact]
    public async Task Constructor_ExistingThreeArgumentShape_StillWorks()
    {
        var client = new SmtpEmailMessagingClient(new CapturingLogger<SmtpEmailMessagingClient>(),
            Options.Create(new EmailConfiguration { Server = "h", ServerPort = 25, FromEmail = "f@example.test" }));

        Assert.Equal("h", client.Host);
        await Task.CompletedTask;
    }
}
