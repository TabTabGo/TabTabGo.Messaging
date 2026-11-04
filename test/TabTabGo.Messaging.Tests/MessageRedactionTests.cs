using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

public class MessageRedactionTests : OfflineTest
{
    [Theory]
    [InlineData("send to bob@example.org now", "send to [email] now")]
    [InlineData("number +971 50 123 4567 invalid", "number [number] invalid")]
    [InlineData("phone 0501234567.", "phone [number].")]
    [InlineData("otp 482913 now", "otp [number] now")]
    [InlineData("code 123 only", "code 123 only")]
    [InlineData("ref 1234 ok", "ref [number] ok")]
    public void Redact_ReplacesEmailsAndNumbers(string input, string expected) =>
        Assert.Equal(expected, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_NullOrEmpty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, MessageRedaction.Redact(null!));
        Assert.Equal(string.Empty, MessageRedaction.Redact(string.Empty));
    }

    [Fact]
    public void Redact_LongText_IsTruncated()
    {
        var result = MessageRedaction.Redact(new string('a', 500));

        Assert.Equal(MessageRedaction.MaxLength + 3, result.Length);
        Assert.EndsWith("...", result);
    }
}
