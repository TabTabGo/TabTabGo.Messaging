using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using TabTabGo.Messaging.Email;
using TabTabGo.Messaging.Email.Imap;
using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.Models;
using TabTabGo.Messaging.TestKit;
using ContentType = TabTabGo.Messaging.Enums.ContentType;

namespace TabTabGo.Messaging.IntegrationTests;

/// <summary>The IMAP read path (MSG-33..MSG-41) over real IMAP protocol against the in-process <see cref="FakeImapServer"/>.</summary>
[Trait("Category", "Integration")]
public sealed class ImapFakeServerTests : IDisposable
{
    private static readonly TimeSpan StepLimit = TimeSpan.FromSeconds(30);

    private readonly ITestOutputHelper _output;
    private readonly FakeImapServer _server;

    public ImapFakeServerTests(ITestOutputHelper output)
    {
        _output = output;
        _server = new FakeImapServer();
    }

    public void Dispose()
    {
        _server.Dispose();
        Assert.Null(_server.LastError); // a crash inside the fake would otherwise only show as a dropped connection
    }

    private ImapEmailMessagingClient Client(string password = "pw") => new(
        Options.Create(new EmailConfiguration
        {
            Server = "127.0.0.1", ServerPort = _server.Port, EnableSSL = false, UserName = "robot", Password = password, Timeout = TimeSpan.FromSeconds(10),
        }),
        NullLogger<ImapEmailMessagingClient>.Instance);

    private static MimeMessage Mail(string subject, string? text, string? html = null, byte[]? attachment = null, string attachmentName = "data.bin", string from = "alice@example.test")
    {
        var message = new MimeMessage { Subject = subject, MessageId = MimeKit.Utils.MimeUtils.GenerateMessageId() };
        message.From.Add(new MailboxAddress("Alice", from));
        message.To.Add(new MailboxAddress("Bob", "bob@example.test"));
        message.Cc.Add(new MailboxAddress("Carol", "carol@example.test"));
        var builder = new BodyBuilder { TextBody = text, HtmlBody = html };
        if (attachment != null) builder.Attachments.Add(attachmentName, attachment);
        message.Body = builder.ToMessageBody();
        return message;
    }

    private Task<T> Run<T>(string step, Func<Task<T>> work) => new Diag(_output).RunAsync(step, StepLimit, _ => work());

    [Fact]
    public async Task GetMessages_ReadsEnvelopeAndTextBody()
    {
        _server.AddMessage("INBOX", Mail("Hello", "body text"));
        using var client = Client();

        var messages = await Run("GetMessages", () => client.GetMessages("INBOX"));

        var message = Assert.Single(messages);
        Assert.Equal("Hello", message.Subject);
        Assert.Equal("body text", message.Body.Trim());
        Assert.Equal(ContentType.Text, message.ContentType);
        Assert.IsType<Sender>(Assert.Single(message.Participants!, p => p.Type == ParticipantType.Sender));
        Assert.Equal("alice@example.test", message.Senders!.Single().Email);
        Assert.Equal("bob@example.test", message.Recipients!.Single().Email);
        Assert.Equal("carol@example.test", message.Cc!.Single().Email);
    }

    [Fact]
    public async Task GetMessages_HtmlBody()
    {
        _server.AddMessage("INBOX", Mail("Html", null, "<b>x</b>"));
        using var client = Client();

        var message = Assert.Single(await Run("GetMessages", () => client.GetMessages("INBOX")));

        Assert.Equal(ContentType.Html, message.ContentType);
        Assert.Contains("<b>x</b>", message.Body);
    }

    [Fact]
    public async Task GetMessages_Attachment_BytesMatchDecodedContent()
    {
        var bytes = Enumerable.Range(0, 300).Select(i => (byte)(i % 251)).ToArray();
        _server.AddMessage("INBOX", Mail("With file", "see attached", attachment: bytes, attachmentName: "report.bin"));
        using var client = Client();

        var message = Assert.Single(await Run("GetMessages", () => client.GetMessages("INBOX")));

        var attachment = Assert.Single(message.Attachments!);
        Assert.Equal("report.bin", attachment.FileName);
        Assert.Equal(bytes, attachment.Content);
    }

    [Fact]
    public async Task GetMessages_NoAttachmentDownload_LeavesAttachmentsEmpty()
    {
        _server.AddMessage("INBOX", Mail("With file", "see attached", attachment: new byte[] { 1, 2, 3 }));
        using var client = Client();

        var message = Assert.Single(await Run("GetMessages", () => client.GetMessages("INBOX", downloadAttachments: false)));

        Assert.Equal(1, message.AttachmentsCount);
        Assert.Null(message.Attachments);
    }

    [Fact]
    public async Task GetMessages_NoTextBody_EmptyBody()
    {
        _server.AddMessage("INBOX", Mail("Only a file", null, attachment: new byte[] { 9, 9 }));
        using var client = Client();

        var message = Assert.Single(await Run("GetMessages", () => client.GetMessages("INBOX")));

        Assert.Equal(string.Empty, message.Body);
        Assert.Single(message.Attachments!);
    }

    [Fact]
    public async Task GetMessages_NoSortCapability_Works_NewestFirst()
    {
        _server.AddMessage("INBOX", Mail("first", "1"));
        _server.AddMessage("INBOX", Mail("second", "2"));
        using var client = Client();

        var newestFirst = await Run("GetMessages", () => client.GetMessages("INBOX"));
        var oldestFirst = await Run("GetMessages oldest first", () => client.GetMessages("INBOX", reverseOrder: false));

        Assert.Equal(new[] { "second", "first" }, newestFirst.Select(m => m.Subject));
        Assert.Equal(new[] { "first", "second" }, oldestFirst.Select(m => m.Subject));
        Assert.DoesNotContain("UID SORT", _server.Commands);
    }

    [Fact]
    public async Task GetMessages_SortCapability_UsesSort()
    {
        using var sorting = new FakeImapServer(offerSort: true);
        sorting.AddMessage("INBOX", Mail("first", "1"));
        sorting.AddMessage("INBOX", Mail("second", "2"));
        using var client = new ImapEmailMessagingClient(
            Options.Create(new EmailConfiguration { Server = "127.0.0.1", ServerPort = sorting.Port, EnableSSL = false, UserName = "robot", Password = "pw" }),
            NullLogger<ImapEmailMessagingClient>.Instance);

        var messages = await Run("GetMessages", () => client.GetMessages("INBOX"));

        Assert.Equal(2, messages.Count);
        Assert.Contains("UID SORT", sorting.Commands);
    }

    [Fact]
    public async Task GetMessages_Limit_TakesTheFirstOfTheOrder()
    {
        for (var i = 0; i < 3; i++) _server.AddMessage("INBOX", Mail("m" + i, "x"));
        using var client = Client();

        var messages = await Run("GetMessages", () => client.GetMessages("INBOX", limit: 2));

        Assert.Equal(new[] { "m2", "m1" }, messages.Select(m => m.Subject));
    }

    [Fact]
    public async Task GetMessagesCount_ReturnsTotal()
    {
        _server.AddMessage("INBOX", Mail("a", "x"));
        _server.AddMessage("INBOX", Mail("b", "x"));
        using var client = Client();

        var count = await Run("GetMessagesCount", () => Task.Run(() => client.GetMessagesCount()));

        Assert.Equal(2, count.Total);
    }

    [Fact]
    public async Task MoveMessages_MovesBetweenFolders()
    {
        _server.AddFolder("Archive");
        var uid = _server.AddMessage("INBOX", Mail("move me", "x"));
        using var client = Client();

        await Run("MoveMessages", async () =>
        {
            await client.MoveMessages(new[] { new UId { Id = uid, Validity = 1 } }, "INBOX", "Archive");
            return true;
        });

        Assert.Empty(_server.Uids("INBOX"));
        Assert.Single(_server.Uids("Archive"));
    }

    [Fact]
    public async Task GetMessages_MissingFolder_Throws404()
    {
        using var client = Client();

        var ex = await Assert.ThrowsAsync<MessageException>(() => Run("GetMessages", () => client.GetMessages("Nope")));

        Assert.Equal("MESSAGING_IMAP_FOLDER_NOT_FOUND", ex.Code);
        Assert.Equal(404, (int)ex.HttpStatusCode);
    }

    [Fact]
    public async Task Login_WrongPassword_Throws_MessageException_WithoutThePassword()
    {
        using var client = Client("wrong-password");

        var ex = await Assert.ThrowsAsync<MessageException>(() => Run("Login", () => Task.Run(() => { client.Login(); return true; })));

        Assert.Equal("MESSAGING_IMAP_LOGIN_FAILED", ex.Code);
        Assert.DoesNotContain("wrong-password", ex.ToString());
    }

    [Fact]
    public async Task Dispose_LogsOut()
    {
        var client = Client();
        await Run("Login", () => Task.Run(() => { client.Login(); return true; }));

        client.Dispose();

        Assert.Contains("LOGOUT", _server.Commands);
    }
}
