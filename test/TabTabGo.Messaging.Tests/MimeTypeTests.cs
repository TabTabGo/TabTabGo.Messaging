using TabTabGo.Messaging.Email.Smtp;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

public class MimeTypeTests : OfflineTest
{
    [Theory]
    [InlineData("a.pdf", "application/pdf")]
    [InlineData("a.txt", "text/plain")]
    [InlineData("a.html", "text/html")]
    [InlineData("a.csv", "text/csv")]
    [InlineData("a.json", "application/json")]
    [InlineData("a.png", "image/png")]
    [InlineData("a.jpg", "image/jpeg")]
    [InlineData("a.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("a.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData("a.unknownext", "application/octet-stream")]
    public void CreateAttachment_UsesMimeKitContentTypeTable(string fileName, string expected)
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });

        using var attachment = SmtpEmailMessagingClient.CreateAttachment(stream, fileName);

        Assert.Equal(expected, attachment.ContentType.MediaType);
        Assert.Equal(fileName, attachment.Name);
    }

    [Fact]
    public void CreateAttachment_NonSeekableStream_Throws()
    {
        using var stream = new NonSeekable();

        Assert.Throws<Exception>(() => SmtpEmailMessagingClient.CreateAttachment(stream, "a.txt"));
    }

    private sealed class NonSeekable : MemoryStream
    {
        public override bool CanSeek => false;
    }
}
