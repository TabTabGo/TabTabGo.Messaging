using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using netDumbster.smtp;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.Models;
using Xunit.Abstractions;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>Real SMTP protocol against an in-process netDumbster server (no network beyond loopback, no Docker).</summary>
[Trait("Category", "Integration")]
public sealed class SmtpNetDumbsterTests : IDisposable
{
    private static readonly TimeSpan SendLimit = TimeSpan.FromSeconds(20);

    private readonly ITestOutputHelper _output;
    private readonly SimpleSmtpServer _server;
    private readonly int _port;

    public SmtpNetDumbsterTests(ITestOutputHelper output)
    {
        _output = output;
        // Picking a free port and binding it again leaves a window in which another process (a parallel test class, the
        // Azurite container, another session) can take it: observed once in 40 runs as "Address already in use".
        // A bind failure is a start-up race, so the fixture picks a new port; no test is retried.
        for (var attempt = 1; ; attempt++)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            _port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            try
            {
                _server = SimpleSmtpServer.Start(_port);
                break;
            }
            catch (SocketException ex) when (attempt < 10)
            {
                _output.WriteLine($"SMTP test server could not bind port {_port} (attempt {attempt}): {ex.Message}");
            }
        }
    }

    public void Dispose() => _server.Dispose();

    private SmtpEmailMessagingClient Client() => new(NullLogger<SmtpEmailMessagingClient>.Instance,
        Options.Create(new EmailConfiguration { Server = "127.0.0.1", ServerPort = _port, EnableSSL = false, FromEmail = "from@example.test", FromEmailDisplay = "From" }));

    // Every send runs under an explicit deadline; a timeout names this test and the step.
    private Task<MessageResult> Send(Func<SmtpEmailMessagingClient, Task<MessageResult>> call, [CallerMemberName] string test = "") =>
        new Diag(_output, test).RunAsync("SMTP SendEmail to the in-process server", SendLimit, _ => call(Client()));

    [Fact]
    public async Task SendEmail_DeliversSubjectBodyAndRecipients()
    {
        var result = await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, new[] { new MailAddress("cc@example.test") },
            Array.Empty<MailAddress>(), "Hello subject", "Hello body", false, null!));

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

        var result = await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, files));

        Assert.True(result.Succeeded);
        var mail = Assert.Single(_server.ReceivedEmail);
        Assert.Equal(2, mail.MessageParts.Length);
        Assert.Contains("note.txt", mail.MessageParts[1].HeaderData);
    }

    [Fact]
    public async Task SendEmail_HtmlBody_IsHtmlMime()
    {
        await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, null!, null!, "s", "<b>x</b>", true, null!));

        var mail = Assert.Single(_server.ReceivedEmail);
        Assert.Contains("text/html", mail.Data);
    }

    [Fact]
    public async Task SendEmail_ServerDown_ReturnsFailedResult()
    {
        _server.Stop();

        var result = await Send(c => c.SendEmail(new[] { new MailAddress("to@example.test") }, null!, null!, "s", "b", false, null!));

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Exception);
    }
}
