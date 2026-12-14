using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using Moq;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using ContentType = TabTabGo.Messaging.Enums.ContentType;

namespace TabTabGo.Messaging.Email.Imap.Tests;

/// <summary>
/// Spec rev 25, R111: the IMAP members the unit tier did not reach (sync folder lookup and count, async connect and login,
/// message reading, moves, timeout and the model accessors), through the public <see cref="IImapClientFactory"/> with MailKit
/// mocked, so none of them is left to the GreenMail integration tier.
/// </summary>
public class ImapMethodCoverageTests : OfflineTest
{
    private sealed class Rig : IImapClientFactory
    {
        public Mock<IImapClient> Client { get; } = new();
        public Mock<IMailFolder> Inbox { get; } = new();
        public bool Connected { get; set; }
        public bool Authenticated { get; set; }

        public Rig(params ImapCapability[] capabilities)
        {
            Client.SetupGet(c => c.IsConnected).Returns(() => Connected);
            Client.SetupGet(c => c.IsAuthenticated).Returns(() => Authenticated);
            Client.SetupGet(c => c.Capabilities).Returns(new ImapCapabilities(capabilities, Array.Empty<string>()));
            Client.SetupGet(c => c.Inbox).Returns(Inbox.Object);
            Client.Setup(c => c.Connect(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()))
                .Callback(() => Connected = true);
            Client.Setup(c => c.ConnectAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<SecureSocketOptions>(), It.IsAny<CancellationToken>()))
                .Callback(() => Connected = true).Returns(Task.CompletedTask);
            Client.Setup(c => c.Authenticate(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Callback(() => Authenticated = true);
            Client.Setup(c => c.AuthenticateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback(() => Authenticated = true).Returns(Task.CompletedTask);
        }

        public IImapClient Create() => Client.Object;

        public Mock<IMailFolder> NamedFolder(string name)
        {
            var folder = new Mock<IMailFolder>();
            folder.SetupGet(f => f.Name).Returns(name);
            var root = new Mock<IMailFolder>();
            root.Setup(f => f.GetSubfolders(It.IsAny<bool>(), It.IsAny<CancellationToken>())).Returns(new List<IMailFolder> { folder.Object });
            root.Setup(f => f.GetSubfoldersAsync(It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<IMailFolder> { folder.Object });
            Client.SetupGet(c => c.PersonalNamespaces).Returns(new FolderNamespaceCollection { new FolderNamespace('/', string.Empty) });
            Client.Setup(c => c.GetFolder(It.IsAny<FolderNamespace>())).Returns(root.Object);
            return folder;
        }
    }

    private static ImapEmailMessagingClient Client(Rig rig) => new(
        Options.Create(new EmailConfiguration { Server = "imap.example.test", ServerPort = 993, EnableSSL = true, UserName = "robot", Password = "pw" }),
        new CapturingLogger<ImapEmailMessagingClient>(), null, rig);

    [Fact]
    public void GetMessagesCount_DefaultFolder_LogsInAndOpensTheInboxReadOnly()
    {
        var rig = new Rig();
        rig.Inbox.SetupGet(f => f.Count).Returns(7);
        rig.Inbox.SetupGet(f => f.Recent).Returns(2);

        var count = Client(rig).GetMessagesCount();

        Assert.Equal(7, count.Total);
        Assert.Equal(2, count.Recent);
        rig.Client.Verify(c => c.Authenticate("robot", "pw", It.IsAny<CancellationToken>()), Times.Once);
        rig.Inbox.Verify(f => f.Open(FolderAccess.ReadOnly, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void GetMessagesCount_SpecialUseFolder_IsResolvedThroughTheSpecialFolder()
    {
        var rig = new Rig(ImapCapability.SpecialUse) { Connected = true, Authenticated = true };
        var sent = new Mock<IMailFolder>();
        sent.SetupGet(f => f.Count).Returns(3);
        rig.Client.Setup(c => c.GetFolder(SpecialFolder.Sent)).Returns(sent.Object);

        Assert.Equal(3, Client(rig).GetMessagesCount("Sent").Total);
    }

    [Fact]
    public void GetMessagesCount_NamedFolderOpenWithOtherAccess_IsReopenedReadOnly()
    {
        var rig = new Rig { Connected = true, Authenticated = true };
        var archive = rig.NamedFolder("Archive");
        archive.SetupGet(f => f.IsOpen).Returns(true);
        archive.SetupGet(f => f.Access).Returns(FolderAccess.ReadWrite);
        archive.SetupGet(f => f.Count).Returns(11);

        Assert.Equal(11, Client(rig).GetMessagesCount("archive").Total);

        archive.Verify(f => f.Close(false, It.IsAny<CancellationToken>()), Times.Once);
        archive.Verify(f => f.Open(FolderAccess.ReadOnly, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetMessages_NotConnected_ConnectsAndLogsInAsync_ThenReadsTheMessageAndItsAttachment()
    {
        var rig = new Rig();
        var uid = new UniqueId(7, 42); // (validity, id)
        var textBody = new BodyPartText(new MimeKit.ContentType("text", "plain"), "1");
        var attachmentPart = new BodyPartBasic(new MimeKit.ContentType("application", "pdf"), "2")
        {
            ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
        };
        var envelope = new Envelope { MessageId = "<m1@example.test>", Subject = "Hello", Date = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero) };
        envelope.From.Add(new MailboxAddress("Ann", "ann@example.test"));
        envelope.To.Add(new MailboxAddress("Bob", "bob@example.test"));
        envelope.Bcc.Add(new MailboxAddress("Di", "di@example.test"));
        var summary = new Mock<IMessageSummary>();
        summary.SetupGet(s => s.UniqueId).Returns(uid);
        summary.SetupGet(s => s.Envelope).Returns(envelope);
        summary.SetupGet(s => s.Size).Returns(1234u);
        summary.SetupGet(s => s.TextBody).Returns(textBody);
        summary.SetupGet(s => s.Attachments).Returns(new[] { attachmentPart });
        summary.SetupGet(s => s.BodyParts).Returns(new[] { attachmentPart });
        rig.Inbox.Setup(f => f.SearchAsync(It.IsAny<SearchQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<UniqueId> { uid });
        rig.Inbox.Setup(f => f.FetchAsync(It.IsAny<IList<UniqueId>>(), It.IsAny<IFetchRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<IMessageSummary> { summary.Object });
        rig.Inbox.Setup(f => f.GetBodyPartAsync(uid, textBody, It.IsAny<CancellationToken>(), It.IsAny<ITransferProgress>()))
            .ReturnsAsync(new TextPart("plain") { Text = "body text" });
        rig.Inbox.Setup(f => f.GetBodyPartAsync(uid, attachmentPart, It.IsAny<CancellationToken>(), It.IsAny<ITransferProgress>()))
            .ReturnsAsync(new MimePart("application", "pdf") { FileName = "report.pdf", Content = new MimeContent(new MemoryStream(new byte[] { 1, 2, 3 })) });

        var message = Assert.Single(await Client(rig).GetMessages("INBOX"));

        rig.Client.Verify(c => c.ConnectAsync("imap.example.test", 993, SecureSocketOptions.SslOnConnect, It.IsAny<CancellationToken>()), Times.Once);
        rig.Client.Verify(c => c.AuthenticateAsync("robot", "pw", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(42u, message.UniqueId!.Id);
        Assert.Equal("<m1@example.test>", message.MessageId);
        Assert.Equal(ContentType.Text, message.ContentType);
        Assert.Equal("body text", message.Body);
        Assert.Equal("di@example.test", Assert.Single(message.Bcc!).Email);
        var attachment = Assert.Single(message.Attachments!);
        Assert.Equal("report.pdf", attachment.FileName);
        Assert.Equal(new byte[] { 1, 2, 3 }, attachment.Content);
    }

    [Fact]
    public async Task MoveMessages_WithoutToken_MovesTheUidsToTheTargetFolder()
    {
        var rig = new Rig { Connected = true, Authenticated = true };
        var archive = rig.NamedFolder("Archive");
        IList<UniqueId>? moved = null;
        IMailFolder? destination = null;
        rig.Inbox.Setup(f => f.MoveToAsync(It.IsAny<IList<UniqueId>>(), It.IsAny<IMoveRequest>(), It.IsAny<CancellationToken>()))
            .Callback((IList<UniqueId> ids, IMoveRequest request, CancellationToken _) => (moved, destination) = (ids, request.Destination))
            .ReturnsAsync(UniqueIdMap.Empty);

        await Client(rig).MoveMessages(new[] { new UId { Id = 5, Validity = 9 } }, "inbox", "Archive");

        var id = Assert.Single(moved!);
        Assert.Equal(5u, id.Id);
        Assert.Equal(9u, id.Validity);
        Assert.Same(archive.Object, destination);
        rig.Inbox.Verify(f => f.OpenAsync(FolderAccess.ReadWrite, It.IsAny<CancellationToken>()), Times.Once);
        archive.Verify(f => f.OpenAsync(It.IsAny<FolderAccess>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void SetTimeout_SetsTheMailKitTimeout()
    {
        var rig = new Rig();

        Client(rig).SetTimeout(1500);

        rig.Client.VerifySet(c => c.Timeout = 1500, Times.Once);
    }

    [Fact]
    public void ImapEmailMessage_MessageIdAndBcc_ReadBackWhatWasSet()
    {
        var bcc = new Participant { Email = "di@example.test", Type = ParticipantType.BlindCarbonCopy };

        var message = new ImapEmailMessage { MessageId = "<m1@example.test>", Bcc = new List<Participant> { bcc } };

        Assert.Equal("<m1@example.test>", message.MessageId);
        Assert.Same(bcc, Assert.Single(message.Bcc!));
    }

    [Fact]
    public void ImapAttachment_ContentStream_ReadsBackTheContent()
    {
        var attachment = new ImapAttachment { ContentStream = new MemoryStream(new byte[] { 1, 2, 3 }) };

        using var stream = attachment.ContentStream;
        using var copy = new MemoryStream();
        stream!.CopyTo(copy);

        Assert.Equal(new byte[] { 1, 2, 3 }, copy.ToArray());
    }
}
