using System.Net.Mail;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Offline surface of the IMAP client; the protocol itself is exercised by the GreenMail tier on v10.</summary>
public class ImapClientTests : OfflineTest
{
    private static ImapEmailMessagingClient Client() => new(
        Options.Create(new EmailConfiguration { Server = "imap.example.test", ServerPort = 993 }),
        NullLogger<ImapEmailMessagingClient>.Instance);

    [Fact]
    public void Constructor_DoesNotConnect() => Assert.NotNull(Client());

    [Fact]
    public async Task SendEmail_IsNotImplemented_ImapIsReadOnly() =>
        await Assert.ThrowsAsync<NotImplementedException>(() => Client().SendEmail(new MailAddress("a@example.test"),
            new[] { new MailAddress("b@example.test") }, null!, null!, "s", "b", false, null!));
}
