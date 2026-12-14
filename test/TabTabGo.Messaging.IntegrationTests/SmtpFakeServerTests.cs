using System.Net.Mail;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>Real SMTP protocol (MailKit) against the in-process <see cref="FakeSmtpServer"/>: loopback only, no Docker.</summary>
[Trait("Category", "Integration")]
public sealed class SmtpFakeServerTests : IDisposable
{
    private static readonly TimeSpan SendLimit = TimeSpan.FromSeconds(20);

    private readonly ITestOutputHelper _output;
    private readonly FakeSmtpServer _server;

    public SmtpFakeServerTests(ITestOutputHelper output)
    {
        _output = output;
        _server = new FakeSmtpServer(offerAuth: true);
    }

    public void Dispose() => _server.Dispose();

    private SmtpEmailMessagingClient Client(string? userName = null) => new(NullLogger<SmtpEmailMessagingClient>.Instance,
        Options.Create(new EmailConfiguration
        {
            Server = "127.0.0.1", ServerPort = _server.Port, EnableSSL = false, FromEmail = "from@example.test", FromEmailDisplay = "From",
            UserName = userName, Password = userName == null ? null : "pw", Timeout = TimeSpan.FromSeconds(10),
        }));

    // Every send runs under an explicit deadline; a timeout names this test and the step.
    private Task<MessageResult> Send(Func<SmtpEmailMessagingClient, Task<MessageResult>> call, string? userName = null, [CallerMemberName] string test = "") =>
        new Diag(_output, test).RunAsync("SMTP SendEmail to the in-process server", SendLimit, _ => call(Client(userName)));

    private static MimeMessage Parse(ReceivedMail mail)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(mail.Data));
        return MimeMessage.Load(stream);
    }

    [Fact]
    public async Task SendEmail_DeliversSubjectBodyAndRecipients()
    {
        var result = await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, new[] { new MailAddress("cc@example.test") },
            Array.Empty<MailAddress>(), "Hello subject", "Hello body", false, null));

        Assert.True(result.Succeeded);
        var mail = Assert.Single(_server.Mails);
        var mime = Parse(mail);
        Assert.Equal("Hello subject", mime.Subject);
        Assert.Contains("Hello body", mime.TextBody);
        Assert.Equal("from@example.test", mail.MailFrom);
        Assert.Contains("to@example.test", mail.Recipients);
        Assert.Contains("cc@example.test", mail.Recipients);
        Assert.Null(mail.AuthUser);
    }

    [Fact]
    public async Task SendEmail_WithAttachment_DeliversTheBytes()
    {
        var files = new List<KeyValuePair<string, Stream>> { new("note.txt", new MemoryStream("attachment-content"u8.ToArray())) };

        var result = await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, null, null, "s", "b", false, files));

        Assert.True(result.Succeeded);
        var attachment = Assert.Single(Parse(Assert.Single(_server.Mails)).Attachments.OfType<MimePart>());
        using var ms = new MemoryStream();
        attachment.Content.DecodeTo(ms);
        Assert.Equal("attachment-content", System.Text.Encoding.UTF8.GetString(ms.ToArray()));
        Assert.Equal("note.txt", attachment.FileName);
    }

    [Fact]
    public async Task SendEmail_HtmlBody_IsHtmlMime()
    {
        await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, null, null, "s", "<b>x</b>", true, null));

        Assert.Contains("<b>x</b>", Parse(Assert.Single(_server.Mails)).HtmlBody);
    }

    [Fact]
    public async Task SendEmail_WithUserName_Authenticates()
    {
        var result = await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, null, null, "s", "b", false, null), userName: "robot");

        Assert.True(result.Succeeded);
        Assert.Equal("robot", Assert.Single(_server.Mails).AuthUser);
    }

    [Fact]
    public async Task SendEmail_ServerDown_ReturnsFailedResult()
    {
        _server.Dispose();

        var result = await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, null, null, "s", "b", false, null));

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Exception);
    }

    [Fact]
    public async Task SendMessage_DeliversThroughTheBaseClient()
    {
        var message = new EmailMessage { Subject = "via message", Body = "text" };
        message.AddRecipient(new Recipient { Email = "to@example.test" });

        Assert.True(await new Diag(_output).RunAsync("SendMessage", SendLimit, _ => Client().SendMessage(message)));

        Assert.Equal("from@example.test", Assert.Single(_server.Mails).MailFrom);
    }
}
