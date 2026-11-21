using System.Diagnostics;
using TabTabGo.Messaging.Exceptions;

namespace TabTabGo.Messaging.Tests;

/// <summary>Adversarial-length input for each pattern the round-2 fix added: the filter stays linear and never falls back to "[redacted]".</summary>
public class RedactionRound2Tests
{
    public static IEnumerable<object[]> Hostile() => new[]
    {
        new object[] { "xml open tag without end", "<Password" + string.Concat(Enumerable.Repeat(" a", 50_000)) },
        new object[] { "xml element never closed", "<ApiKey>" + new string('a', 100_000) },
        new object[] { "xml many openers", string.Concat(Enumerable.Repeat("<Password>", 20_000)) },
        new object[] { "authorization any scheme", "Authorization: " + string.Concat(Enumerable.Repeat("x ", 50_000)) },
        new object[] { "authorization repeated", string.Concat(Enumerable.Repeat("Authorization: a ", 20_000)) },
        new object[] { "url-encoded email", string.Concat(Enumerable.Repeat("a%40", 30_000)) },
        new object[] { "url-encoded email, no domain", new string('a', 50_000) + "%40" },
        new object[] { "slash separated digits", string.Concat(Enumerable.Repeat("1/", 60_000)) },
        new object[] { "dotted groups", string.Concat(Enumerable.Repeat("1.", 60_000)) },
        new object[] { "dotted quads", string.Concat(Enumerable.Repeat("1.1.1.1.", 20_000)) },
        new object[] { "mac signature", "MAC signature found in the HTTP request '" + new string('a', 100_000) },
        new object[] { "mac signature repeated", string.Concat(Enumerable.Repeat("MAC signature found in the HTTP request ", 5_000)) },
        new object[] { "pass and key names", string.Concat(Enumerable.Repeat("-pass", 20_000)) + "=x" },
        new object[] { "unterminated cdata", "<Password><![CDATA[" + new string('a', 4_000) },
        new object[] { "unterminated cdata, long", "<Password><![CDATA[" + new string('a', 100_000) },
        new object[] { "many cdata openers", string.Concat(Enumerable.Repeat("<Password><![CDATA[", 20_000)) },
        new object[] { "many closed cdata", string.Concat(Enumerable.Repeat("<Password><![CDATA[x]]>", 20_000)) },
        new object[] { "cdata with brackets", "<ApiKey><![CDATA[" + string.Concat(Enumerable.Repeat("]]", 30_000)) },
        new object[] { "url-encoded separators", string.Concat(Enumerable.Repeat("password%3", 20_000)) },
        new object[] { "key names", string.Concat(Enumerable.Repeat("secret_", 20_000)) + "key=x" },
    };

    [Theory]
    [MemberData(nameof(Hostile))]
    public void Redact_HostileLongInput_StaysLinearAndFailsNoShorterThanTheCap(string shape, string input)
    {
        var watch = Stopwatch.StartNew();

        var result = MessageRedaction.Redact(input);

        Assert.True(watch.ElapsedMilliseconds < 3000, $"{shape}: took {watch.ElapsedMilliseconds} ms");
        Assert.NotEqual("[redacted]", result);
        Assert.True(result.Length <= MessageRedaction.MaxLength + 3, shape);
    }

    [Theory]
    [InlineData("<Password>hunter2</Password>", "hunter2")]
    [InlineData("Authorization: Digest username=\"u\", nonce=\"n0nc3x\"", "n0nc3x")]
    [InlineData("a=1 key: kv9zz", "kv9zz")]
    [InlineData("john.doe%40example.com", "example")]
    [InlineData("<Password><![CDATA[hunter2]]></Password>", "hunter2")]
    [InlineData("<Password><![CDATA[hunter2", "hunter2")]
    [InlineData("<ApiKey>\r\n  <![CDATA[a]]b]]>\r\n</ApiKey>", "a]]b")]
    public void Redact_NewShapes_LeaveNothingOfTheSecret(string input, string secret) =>
        Assert.DoesNotContain(secret, MessageRedaction.Redact(input));
}
