using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using netDumbster.smtp;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Smtp;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>Real SMTP protocol against an in-process netDumbster server (no network beyond loopback, no Docker).</summary>
[Trait("Category", "Integration")]
public sealed class SmtpNetDumbsterTests : IDisposable
{
    private readonly SimpleSmtpServer _server;
    private readonly int _port;

    public SmtpNetDumbsterTests()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        _port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _server = SimpleSmtpServer.Start(_port);
    }

    public void Dispose() => _server.Dispose();

    private SmtpEmailMessagingClient Client() => new(NullLogger<SmtpEmailMessagingClient>.Instance,
        Options.Create(new EmailConfiguration { Server = "127.0.0.1", ServerPort = _port, EnableSSL = false, FromEmail = "from@example.test", FromEmailDisplay = "From" }));

    [Fact]
    public async Task SendEmail_DeliversSubjectBodyAndRecipients()
    {
        var result = await Client().SendEmail(new[] { new MailAddress("to@example.test") }, new[] { new MailAddress("cc@example.test") },
            Array.Empty<MailAddress>(), "Hello subject", "Hello body", false, null!);

        Assert.True(result.Succeeded);
        var mail = Assert.Single(_server.ReceivedEmail);
        Assert.Equal("Hello subject", mail.Subject);
        Assert.Contains("Hello body", mail.MessageParts[0].BodyData);
        Assert.Contains(mail.ToAddresses, a => a.Address == "to@example.test");
        Assert.Contains("cc@example.test", mail.Data);
    }

    [Fact]
    public async Task SendEmail_WithAttachment_DeliversTheBytes()
    {
        var files = new List<KeyValuePair<string, Stream>> { new("note.txt", new MemoryStream("attachment-content"u8.ToArray())) };

        var result = await Client().SendEmail(new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, files);

        Assert.True(result.Succeeded);
        var mail = Assert.Single(_server.ReceivedEmail);
        Assert.Equal(2, mail.MessageParts.Length);
        Assert.Contains("note.txt", mail.MessageParts[1].HeaderData);
    }

    [Fact]
    public async Task SendEmail_HtmlBody_IsHtmlMime()
    {
        await Client().SendEmail(new[] { new MailAddress("to@example.test") }, null!, null!, "s", "<b>x</b>", true, null!);

        var mail = Assert.Single(_server.ReceivedEmail);
        Assert.Contains("text/html", mail.Data);
    }

    [Fact]
    public async Task SendEmail_ServerDown_ReturnsFailedResult()
    {
        _server.Stop();

        var result = await Client().SendEmail(new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Exception);
    }
}
