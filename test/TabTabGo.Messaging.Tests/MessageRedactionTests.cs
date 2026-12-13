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

    [Theory]
    [InlineData("call +1 (555) 123-4567 now")]
    [InlineData("call 555-123-4567 now")]
    [InlineData("call 05 5512 3456 now")]
    [InlineData("call +971.50.123.4567 now")]
    public void Redact_FormattedPhoneNumbers_AreFullyRemoved(string input)
    {
        var result = MessageRedaction.Redact(input);

        Assert.Equal("call [number] now", result);
    }

    [Fact]
    public void Redact_ShortDigitRuns_AreKept() => Assert.Equal("id abc12def x9 ab123", MessageRedaction.Redact("id abc12def x9 ab123"));

    [Fact]
    public void Redact_DigitsInsideAnIdentifier_AreRedactedWhenFourOrMore() =>
        Assert.Equal("request req-[number]-x and ABC[number]DEF", MessageRedaction.Redact("request req-482913-x and ABC123456DEF"));

    [Theory]
    [InlineData("Twilio error Code: 30003 for message", "Twilio error Code: [number] for message")]
    [InlineData("Code 21211 invalid", "Code [number] invalid")]
    [InlineData("Your verification code: 482913", "Your verification code: [number]")]
    [InlineData("Your code 7731 expires soon", "Your code [number] expires soon")]
    [InlineData("Code 839201 expires", "Code [number] expires")]
    [InlineData("your verification code 839201", "your verification code [number]")]
    [InlineData("server answered HTTP/1.1 503 here", "server answered HTTP/1.1 503 here")]
    [InlineData("needs SDK 8.0.400 or later", "needs SDK 8.0.400 or later")]
    [InlineData("Code: 30003 to +971501234567", "Code: [number] to [number]")]
    [InlineData("call 555.123.4567 now", "call [number] now")]
    public void Redact_OnlyHttpStatusAndVersionsSurvive_EverythingElseWithFourDigitsDoesNot(string input, string expected) =>
        Assert.Equal(expected, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_LongDigitRun_IsFastAndRedacted()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = MessageRedaction.Redact(new string('7', 100_000) + " " + string.Join(" ", Enumerable.Repeat("1-", 50_000)));

        Assert.True(watch.ElapsedMilliseconds < 2000, $"took {watch.ElapsedMilliseconds} ms");
        Assert.DoesNotContain("7777", result);
    }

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
