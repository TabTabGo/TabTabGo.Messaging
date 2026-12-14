using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using Moq;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using ContentType = TabTabGo.Messaging.Enums.ContentType;

namespace TabTabGo.Messaging.Tests;

/// <summary>
/// Spec rev 25, R111 / R112: every IMAP client method through the internal <see cref="IImapClient"/> seam, with MailKit mocked, so
/// the unit tier reaches connect, login, folder lookup, fetch, move, timeout and close without a socket.
/// </summary>
public class ImapSeamTests : OfflineTest
{
    private sealed class Rig
    {
        public Mock<IImapClient> Client { get; } = new();
        public Mock<IMailFolder> Inbox { get; } = new();
        public HashSet<string> Mechanisms { get; } = new() { "XOAUTH2", "PLAIN" };
        public bool Connected { get; set; }
        public bool Authenticated { get; set; }

        public Rig()
        {
            Client.SetupGet(c => c.IsConnected).Returns(() => Connected);
            Client.SetupGet(c => c.IsAuthenticated).Returns(() => Authenticated);
            Client.SetupGet(c => c.AuthenticationMechanisms).Returns(Mechanisms);
            Client.SetupGet(c => c.Capabilities).Returns(ImapCapabilities.None);
            Client.SetupGet(c => c.Inbox).Returns(Inbox.Object);
            Client.Setup(c => c.Connect(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .Callback(() => Connected = true);
            Client.Setup(c => c.Authenticate(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback(() => Authenticated = true);
            Inbox.SetupGet(f => f.FullName).Returns("INBOX");
        }

        public ImapEmailMessagingClient Create() => new(
            Options.Create(new EmailConfiguration { Server = "imap.example.test", ServerPort = 993, EnableSSL = true, UserName = "robot", Password = "pw" }),
            NullLogger<ImapEmailMessagingClient>.Instance, null!, Client.Object);
    }

    [Fact]
    public void Connect_UsesTheGivenEndpoint()
    {
        var rig = new Rig();

        rig.Create().Connect("imap.example.test", 993, true);

        rig.Client.Verify(c => c.Connect("imap.example.test", 993, true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Connect_Fails_ThrowsWithTheEndpointAndTheCause()
    {
        var rig = new Rig();
        rig.Client.Setup(c => c.Connect(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Throws(new IOException("refused"));

        var ex = Assert.Throws<Exception>(() => rig.Create().Connect("imap.example.test", 993, false));

        Assert.Contains("imap.example.test on port 993", ex.Message);
        Assert.Contains("refused", ex.Message);
    }

    [Fact]
    public void Login_NotConnected_ConnectsFromConfiguration_DropsXOAuth2_AndAuthenticates()
    {
        var rig = new Rig();

        rig.Create().Login();

        rig.Client.Verify(c => c.Connect("imap.example.test", 993, true, It.IsAny<CancellationToken>()), Times.Once);
        rig.Client.Verify(c => c.Authenticate("robot", "pw", It.IsAny<CancellationToken>()), Times.Once);
        Assert.DoesNotContain("XOAUTH2", rig.Mechanisms);
    }

    [Fact]
    public void Login_Fails_Throws()
    {
        var rig = new Rig { Connected = true };
        rig.Client.Setup(c => c.Authenticate(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Throws(new AuthenticationException("bad credentials"));

        var ex = Assert.Throws<Exception>(() => rig.Create().Login("someone", "other"));

        Assert.StartsWith("Authentication failed.", ex.Message);
    }

    [Fact]
    public void GetMessagesCount_DefaultFolder_LogsInAndOpensTheInboxReadOnly()
    {
        var rig = new Rig();
        rig.Inbox.SetupGet(f => f.Count).Returns(7);
        rig.Inbox.SetupGet(f => f.Recent).Returns(2);

        var count = rig.Create().GetMessagesCount();

        Assert.Equal(7, count.Total);
        Assert.Equal(2, count.Recent);
        rig.Client.Verify(c => c.Authenticate("robot", "pw", It.IsAny<CancellationToken>()), Times.Once);
        rig.Inbox.Verify(f => f.Open(FolderAccess.ReadOnly, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void GetMessagesCount_SpecialUseFolder_IsResolvedThroughTheSpecialFolder()
    {
        var rig = new Rig { Connected = true, Authenticated = true };
        var sent = new Mock<IMailFolder>();
        rig.Client.SetupGet(c => c.Capabilities).Returns(ImapCapabilities.SpecialUse);
        rig.Client.Setup(c => c.GetFolder(SpecialFolder.Sent)).Returns(sent.Object);
        sent.SetupGet(f => f.Count).Returns(3);

        Assert.Equal(3, rig.Create().GetMessagesCount("Sent").Total);
    }

    [Fact]
    public void GetMessagesCount_NamedFolder_IsFoundUnderThePersonalNamespace_AndReopenedWithTheRequestedAccess()
    {
        var rig = new Rig { Connected = true, Authenticated = true };
        var root = new Mock<IMailFolder>();
        var archive = new Mock<IMailFolder>();
        archive.SetupGet(f => f.Name).Returns("Archive");
        archive.SetupGet(f => f.IsOpen).Returns(true);
        archive.SetupGet(f => f.Access).Returns(FolderAccess.ReadWrite);
        archive.SetupGet(f => f.Count).Returns(11);
        root.Setup(f => f.GetSubfolders(It.IsAny<bool>(), It.IsAny<CancellationToken>())).Returns(new List<IMailFolder> { archive.Object });
        rig.Client.SetupGet(c => c.PersonalNamespaces).Returns(new FolderNamespaceCollection { new FolderNamespace('/', string.Empty) });
        rig.Client.Setup(c => c.GetFolder(It.IsAny<FolderNamespace>())).Returns(root.Object);

        Assert.Equal(11, rig.Create().GetMessagesCount("archive").Total);

        archive.Verify(f => f.Close(It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Once);
        archive.Verify(f => f.Open(FolderAccess.ReadOnly, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetMessages_MapsTheEnvelope_BodyAndAttachments()
    {
        var rig = new Rig { Connected = true, Authenticated = true };
        var uid = new UniqueId(7, 42); // (validity, id)
        var textBody = new BodyPartText(new MimeKit.ContentType("text", "plain"), "1");
        var attachmentPart = new BodyPartBasic(new MimeKit.ContentType("application", "pdf"), "2")
        {
            ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
        };
        var envelope = new Envelope { MessageId = "<m1@example.test>", Subject = "Hello", Date = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero) };
        envelope.From.Add(new MailboxAddress("Ann", "ann@example.test"));
        envelope.Sender.Add(new MailboxAddress("Ann", "ann@example.test"));
        envelope.ReplyTo.Add(new MailboxAddress("Desk", "desk@example.test"));
        envelope.To.Add(new MailboxAddress("Bob", "bob@example.test"));
        envelope.Cc.Add(new MailboxAddress("Cy", "cy@example.test"));
        envelope.Bcc.Add(new MailboxAddress("Di", "di@example.test"));
        var summary = new Mock<IMessageSummary>();
        summary.SetupGet(s => s.UniqueId).Returns(uid);
        summary.SetupGet(s => s.Envelope).Returns(envelope);
        summary.SetupGet(s => s.Size).Returns(1234u);
        summary.SetupGet(s => s.HtmlBody).Returns((BodyPartText)null!);
        summary.SetupGet(s => s.TextBody).Returns(textBody);
        summary.SetupGet(s => s.Attachments).Returns(new[] { attachmentPart });
        summary.SetupGet(s => s.BodyParts).Returns(new[] { attachmentPart });
        rig.Inbox.Setup(f => f.SortAsync(It.IsAny<SearchQuery>(), It.IsAny<IList<OrderBy>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<UniqueId> { uid });
        rig.Inbox.Setup(f => f.FetchAsync(It.IsAny<IList<UniqueId>>(), It.IsAny<IFetchRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<IMessageSummary> { summary.Object });
        rig.Inbox.Setup(f => f.GetBodyPartAsync(uid, textBody, It.IsAny<CancellationToken>(), It.IsAny<ITransferProgress>()))
            .ReturnsAsync(new TextPart("plain") { Text = "body text" });
        rig.Inbox.Setup(f => f.GetBodyPart(uid, attachmentPart, It.IsAny<CancellationToken>(), It.IsAny<ITransferProgress>()))
            .Returns(new MimePart("application", "pdf") { FileName = "report.pdf", Content = new MimeContent(new MemoryStream(new byte[] { 1, 2, 3 })) });

        var message = Assert.Single(await rig.Create().GetMessages("INBOX"));

        Assert.Equal(42u, message.UniqueId.Id);
        Assert.Equal(7u, message.UniqueId.Validity);
        Assert.Equal("<m1@example.test>", message.MessageId);
        Assert.Equal("Hello", message.Subject);
        Assert.Equal(ContentType.Text, message.ContentType);
        Assert.Equal("body text", message.Body);
        Assert.Equal(1234L, message.Size);
        Assert.Equal("ann@example.test", Assert.Single(message.From).Email);
        Assert.Equal("desk@example.test", Assert.Single(message.ReplyTo).Email);
        Assert.Equal("cy@example.test", Assert.Single(message.Cc).Email);
        Assert.Equal("di@example.test", Assert.Single(message.Bcc).Email);
        var attachment = Assert.Single(message.Attachments);
        Assert.Equal("report.pdf", attachment.FileName);
        Assert.Equal("application/pdf", attachment.ContentType);
    }

    [Fact]
    public async Task MoveMessages_MovesTheUidsToTheTargetFolder()
    {
        var rig = new Rig { Connected = true, Authenticated = true };
        var archive = new Mock<IMailFolder>();
        archive.SetupGet(f => f.Name).Returns("Archive");
        archive.SetupGet(f => f.FullName).Returns("Archive");
        var root = new Mock<IMailFolder>();
        root.Setup(f => f.GetSubfolders(It.IsAny<bool>(), It.IsAny<CancellationToken>())).Returns(new List<IMailFolder> { archive.Object });
        rig.Client.SetupGet(c => c.PersonalNamespaces).Returns(new FolderNamespaceCollection { new FolderNamespace('/', string.Empty) });
        rig.Client.Setup(c => c.GetFolder(It.IsAny<FolderNamespace>())).Returns(root.Object);
        IList<UniqueId>? moved = null;
        rig.Inbox.Setup(f => f.MoveToAsync(It.IsAny<IList<UniqueId>>(), archive.Object, It.IsAny<CancellationToken>()))
            .Callback((IList<UniqueId> ids, IMailFolder _, CancellationToken _) => moved = ids)
            .ReturnsAsync(UniqueIdMap.Empty);

        await rig.Create().MoveMessages(new[] { new UId { Id = 5, Validity = 9 } }, "inbox", "Archive");

        var id = Assert.Single(moved!);
        Assert.Equal(5u, id.Id);
        Assert.Equal(9u, id.Validity);
        rig.Inbox.Verify(f => f.Open(FolderAccess.ReadWrite, It.IsAny<CancellationToken>()), Times.Once);
        archive.Verify(f => f.Open(It.IsAny<FolderAccess>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void SetTimeout_SetsTheMailKitTimeout()
    {
        var rig = new Rig();

        rig.Create().SetTimeout(1500);

        rig.Client.VerifySet(c => c.Timeout = 1500, Times.Once);
    }

    [Fact]
    public void Close_Connected_DisconnectsAndDisposes()
    {
        var rig = new Rig { Connected = true };

        rig.Create().Close();

        rig.Client.Verify(c => c.Disconnect(true, It.IsAny<CancellationToken>()), Times.Once);
        rig.Client.Verify(c => c.Dispose(), Times.Once);
    }

    [Fact]
    public void ImapEmailMessage_MessageIdReplyToAndBcc_ReadBackWhatWasSet()
    {
        var replyTo = new Participant { Email = "desk@example.test", Type = ParticipantType.ReplyTo };
        var bcc = new Participant { Email = "di@example.test", Type = ParticipantType.BlindCarbonCopy };

        var message = new ImapEmailMessage { MessageId = "<m1@example.test>", ReplyTo = new List<Participant> { replyTo }, Bcc = new List<Participant> { bcc } };

        Assert.Equal("<m1@example.test>", message.MessageId);
        Assert.Same(replyTo, Assert.Single(message.ReplyTo));
        Assert.Same(bcc, Assert.Single(message.Bcc));
    }

    [Fact]
    public void ImapAttachment_ContentStream_ReadsBackTheContent()
    {
        var attachment = new ImapAttachment { ContentStream = new MemoryStream(new byte[] { 1, 2, 3 }) };

        using var stream = attachment.ContentStream;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);

        Assert.Equal(new byte[] { 1, 2, 3 }, copy.ToArray());
    }
}
