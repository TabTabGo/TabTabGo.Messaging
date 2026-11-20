using System.Net.Mail;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using Microsoft.Extensions.Options;
using Moq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Email.Imap.Tests;

/// <summary>Connection, login, folder lookup, dispose and read-only behaviour of the IMAP client (MSG-36, MSG-37, MSG-41, MSG-42) over a mocked <see cref="IImapClient"/>.</summary>
public class ImapClientTests : OfflineTest
{
    private sealed class Rig : IImapClientFactory
    {
        public Mock<IImapClient> Client { get; } = new();
        public bool Connected { get; set; }
        public bool Authenticated { get; set; }
        public int Created { get; private set; }

        public Rig()
        {
            Client.SetupGet(c => c.IsConnected).Returns(() => Connected);
            Client.SetupGet(c => c.IsAuthenticated).Returns(() => Authenticated);
            Client.SetupGet(c => c.Capabilities).Returns(new ImapCapabilities(Array.Empty<ImapCapability>(), Array.Empty<string>()));
            Client.Setup(c => c.ConnectAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()))
                .Callback(() => Connected = true).Returns(Task.CompletedTask);
            Client.Setup(c => c.Connect(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()))
                .Callback(() => Connected = true);
            Client.Setup(c => c.Authenticate(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Callback(() => Authenticated = true);
            Client.Setup(c => c.AuthenticateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback(() => Authenticated = true).Returns(Task.CompletedTask);
            Client.Setup(c => c.DisconnectAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        public IImapClient Create()
        {
            Created++;
            return Client.Object;
        }
    }

    private static ImapEmailMessagingClient Client(Rig rig) => new(
        Options.Create(new EmailConfiguration { Server = "imap.example.test", ServerPort = 993, UserName = "robot", Password = "pw" }),
        new CapturingLogger<ImapEmailMessagingClient>(), null, rig);

    [Fact]
    public void Constructor_DoesNotConnect()
    {
        var rig = new Rig();

        Assert.NotNull(Client(rig));

        Assert.Equal(1, rig.Created);
        rig.Client.Verify(c => c.Connect(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Constructor_ExistingShape_StillWorks() =>
        Assert.NotNull(new ImapEmailMessagingClient(Options.Create(new EmailConfiguration()), new CapturingLogger<ImapEmailMessagingClient>()));

    [Fact]
    public void Connect_Fails_MessageException_WithCodeAndGenericMessage()
    {
        var rig = new Rig();
        rig.Client.Setup(c => c.Connect(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()))
            .Throws(new IOException("refused by 10.1.2.3"));

        var ex = Assert.Throws<MessageException>(() => Client(rig).Connect("imap.example.test", 993, true));

        Assert.Equal("MESSAGING_IMAP_CONNECT_FAILED", ex.Code);
        Assert.DoesNotContain("10.1.2.3", ex.ToString());
        Assert.NotNull(ex.InnerException);
    }

    [Fact]
    public void Login_Fails_MessageException()
    {
        var rig = new Rig { Connected = true };
        rig.Client.Setup(c => c.Authenticate(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Throws(new AuthenticationException("bad credentials for robot hunter2"));

        var ex = Assert.Throws<MessageException>(() => Client(rig).Login());

        Assert.Equal("MESSAGING_IMAP_LOGIN_FAILED", ex.Code);
        Assert.DoesNotContain("hunter2", ex.Message);
    }

    [Fact]
    public void Login_NotConnected_ConnectsFirst()
    {
        var rig = new Rig();

        Client(rig).Login();

        rig.Client.Verify(c => c.Connect("imap.example.test", 993, It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()), Times.Once);
        rig.Client.Verify(c => c.Authenticate("robot", "pw", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Dispose_Disconnects_AndIsIdempotent()
    {
        var rig = new Rig { Connected = true };
        var client = Client(rig);

        client.Dispose();
        client.Dispose();

        rig.Client.Verify(c => c.Disconnect(true, It.IsAny<CancellationToken>()), Times.Once);
        rig.Client.Verify(c => c.Dispose(), Times.Once);
    }

    [Fact]
    public void Dispose_NotConnected_OnlyDisposes()
    {
        var rig = new Rig();

        Client(rig).Dispose();

        rig.Client.Verify(c => c.Disconnect(It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
        rig.Client.Verify(c => c.Dispose(), Times.Once);
    }

    [Fact]
    public async Task DisposeAsync_Disconnects()
    {
        var rig = new Rig { Connected = true };

        await Client(rig).DisposeAsync();

        rig.Client.Verify(c => c.DisconnectAsync(true, It.IsAny<CancellationToken>()), Times.Once);
        rig.Client.Verify(c => c.Dispose(), Times.Once);
    }

    [Fact]
    public async Task GetFolder_Missing_Throws()
    {
        var rig = new Rig { Connected = true, Authenticated = true };
        var root = new Mock<IMailFolder>();
        root.Setup(f => f.GetSubfoldersAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<IMailFolder>());
        rig.Client.SetupGet(c => c.PersonalNamespaces).Returns(new FolderNamespaceCollection { new FolderNamespace('/', string.Empty) });
        rig.Client.Setup(c => c.GetFolder(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(root.Object);

        var ex = await Assert.ThrowsAsync<MessageException>(() => Client(rig).GetMessages("does-not-exist"));

        Assert.Equal("MESSAGING_IMAP_FOLDER_NOT_FOUND", ex.Code);
        Assert.Equal(404, (int)ex.HttpStatusCode);
    }

    [Fact]
    public async Task SendEmail_NotSupported_ImapIsReadOnly()
    {
        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => Client(new Rig()).SendEmail(new MailAddress("a@example.test"),
            new[] { new MailAddress("b@example.test") }, null, null, "s", "b", false, null));

        Assert.Contains("read-only", ex.Message);
    }

    [Fact]
    public void ImapClientFactory_CreatesAMailKitClient()
    {
        using var client = new ImapClientFactory().Create();

        Assert.IsAssignableFrom<IImapClient>(client);
        Assert.False(client.IsConnected);
    }
}
