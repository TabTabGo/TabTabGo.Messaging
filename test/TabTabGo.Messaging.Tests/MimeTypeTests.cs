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

        var attachment = SmtpEmailMessagingClient.CreateAttachment(stream, fileName);

        Assert.Equal(expected, attachment.ContentType.MimeType);
        Assert.Equal(fileName, attachment.FileName);
    }

    [Fact]
    public void CreateAttachment_NonSeekableStream_IsCopied()
    {
        var attachment = SmtpEmailMessagingClient.CreateAttachment(new TabTabGo.Messaging.TestKit.NonSeekableStream(new byte[] { 1, 2 }), "a.txt");

        using var ms = new MemoryStream();
        attachment.Content.DecodeTo(ms);
        Assert.Equal(new byte[] { 1, 2 }, ms.ToArray());
    }
}
