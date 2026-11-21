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
        new object[] { "namespaced xml openers", string.Concat(Enumerable.Repeat("<a:Password>", 20_000)) },
        new object[] { "namespace without end", "<" + new string('a', 50_000) + ":Password>x" },
        new object[] { "namespace colons", "<" + string.Concat(Enumerable.Repeat("a:", 30_000)) + "Password>x" },
        new object[] { "attribute tag, repeated pairs", "<add " + string.Concat(Enumerable.Repeat("key=\"Password\" ", 5_000)) },
        new object[] { "attribute tag, closed", "<add " + string.Concat(Enumerable.Repeat("key=\"Password\" ", 5_000)) + ">" },
        new object[] { "attribute tag, open quotes", "<a " + string.Concat(Enumerable.Repeat("x=\" ", 20_000)) },
        new object[] { "attribute tag openers", string.Concat(Enumerable.Repeat("<add key=\"ApiKey\" ", 10_000)) },
        new object[] { "authorization digest openers", string.Concat(Enumerable.Repeat("Authorization: Digest ", 5_000)) },
        new object[] { "authorization bare", "Authorization: " + new string('x', 100_000) },
        new object[] { "signature names", "X-" + string.Concat(Enumerable.Repeat("a-signature-", 20_000)) + "=x" },
        new object[] { "camel key names", string.Concat(Enumerable.Repeat("aKey", 20_000)) + "=x" },
        new object[] { "cut expo token", "ExponentPushToken[" + new string('a', 100_000) },
        new object[] { "cut sg key", "SG." + new string('a', 100_000) },
        new object[] { "authorization unknown scheme, many tokens", "Authorization: " + string.Concat(Enumerable.Repeat("aa1 ", 30_000)) },
        new object[] { "authorization unknown scheme, repeated headers", string.Concat(Enumerable.Repeat("Authorization: Foo ab1 ", 10_000)) },
        new object[] { "authorization long tokens", "Authorization: " + new string('a', 60_000) + " " + new string('b', 60_000) },
        new object[] { "authorization mixed case symbol", "Authorization: x " + string.Concat(Enumerable.Repeat("aB-", 40_000)) },
        new object[] { "attribute scanner, repeated openers", string.Concat(Enumerable.Repeat("<a ", 30_000)) },
        new object[] { "attribute scanner, quote openers", string.Concat(Enumerable.Repeat("<a x=\"", 20_000)) },
        new object[] { "attribute scanner, unterminated quote", "<add key=\"ApiKey\" value=\"" + new string('a', 50_000) },
        new object[] { "attribute scanner, 50k quotes", "<a " + string.Concat(Enumerable.Repeat("\"", 50_000)) },
        new object[] { "attribute scanner, alternating quotes", "<add key=\"ApiKey\" " + string.Concat(Enumerable.Repeat("\"'", 25_000)) },
        new object[] { "attribute scanner, many value attributes", "<add key=\"ApiKey\" " + string.Concat(Enumerable.Repeat("value=\"x\" ", 10_000)) },
        new object[] { "attribute scanner, unquoted values", "<add key=\"ApiKey\" " + string.Concat(Enumerable.Repeat("value=x ", 20_000)) },
        new object[] { "attribute scanner, tag never closed", "<add key=\"ApiKey\" value=\"x\" " + new string('a', 60_000) },
        new object[] { "setting value openers", string.Concat(Enumerable.Repeat("<setting name=\"client_secret\"><value>", 20_000)) },
        new object[] { "setting unterminated cdata", string.Concat(Enumerable.Repeat("<setting name=\"password\"><value><![CDATA[", 10_000)) },
        new object[] { "setting holders without values", string.Concat(Enumerable.Repeat("<setting name=\"password\">", 20_000)) },
        new object[] { "setting value never closed", "<setting name=\"password\"><value " + new string('a', 60_000) },
        new object[] { "sg runs", string.Concat(Enumerable.Repeat("SG.aaaaaaaaaaaa ", 20_000)) },
        new object[] { "sg run to the end", "SG." + string.Concat(Enumerable.Repeat("a.", 50_000)) },
        new object[] { "concatenated names", string.Concat(Enumerable.Repeat("subscriptionke", 20_000)) + "=x" },
        new object[] { "concatenated names, dashed", string.Concat(Enumerable.Repeat("master-primarykey-", 20_000)) + "=x" },
        new object[] { "scanner: 50k tag openers with quotes", string.Concat(Enumerable.Repeat("<a x=\"", 50_000)) },
        new object[] { "scanner: 50k lone quotes", string.Concat(Enumerable.Repeat("\"", 50_000)) },
        new object[] { "scanner: tag then 50k lone quotes", "<a x=1 " + string.Concat(Enumerable.Repeat("\"", 50_000)) },
        new object[] { "scanner: alternating quote kinds", "<a x=" + string.Concat(Enumerable.Repeat("\"'", 50_000)) },
        new object[] { "scanner: 100k angle brackets", new string('<', 100_000) },
        new object[] { "scanner: credential openers with open quotes", string.Concat(Enumerable.Repeat("<add key=\"ApiKey\" value=\"", 10_000)) },
        new object[] { "scanner: nested tags without credentials", string.Concat(Enumerable.Repeat("<a b=\"c\" ", 20_000)) },
        new object[] { "authorization: many tokens after prose", "Authorization: Foo invalid " + string.Concat(Enumerable.Repeat("word ", 20_000)) },
        new object[] { "authorization: many opaque tokens", "Authorization: Foo invalid " + string.Concat(Enumerable.Repeat("ab1 ", 30_000)) },
        new object[] { "authorization: quoted key openers", string.Concat(Enumerable.Repeat("\"Authorization\":\"x ", 10_000)) },
        new object[] { "encoded separators", string.Concat(Enumerable.Repeat("%26sig%3D", 30_000)) },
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

    // The input cap (4,000 characters) can cut a token in half: nothing of the part that survives the cut may remain.
    [Theory]
    [InlineData("ExponentPushToken[QzXqQzXqQzXqQzXq]", 22)]
    [InlineData("Bearer QzXqQzXqQzXqQzXq", 14)]
    [InlineData("SG.QzXqQzXqQzXq.QzXqQzXqQzXq", 20)]
    [InlineData("AWS_SECRET_ACCESS_KEY=QzXqQzXqQzXqQzXq", 28)]
    [InlineData("<ns:Password><![CDATA[QzXqQzXqQzXqQzXq]]></ns:Password>", 32)]
    public void Redact_TokenCutByTheInputCap_LeavesNoPartOfIt(string tail, int visible)
    {
        // 4,000 characters before the token's visible part: the filter's input cap cuts the token after `visible` characters.
        var text = string.Concat(Enumerable.Repeat("x ", (4000 - visible) / 2)) + tail;

        var result = MessageRedaction.Redact(text);

        Assert.DoesNotContain("QzXq", result);
    }

    // An SG. key cut at ANY offset by the end of the input leaves none of its characters.
    [Fact]
    public void Redact_SgKeyCutAtEveryOffset_LeavesNothingOfIt()
    {
        const string key = "SG.QQQQQQQQQQQQQQ.WWWWWWWWWWWW";
        for (var length = 4; length <= key.Length; length++)
        {
            var result = MessageRedaction.Redact("key " + key.Substring(0, length));

            Assert.DoesNotContain("Q", result);
            Assert.DoesNotContain("W", result);
        }
    }

    // No code path is quadratic: a 4,000-character input of one long word must neither time out (the "[redacted]" fallback) nor take long.
    [Theory]
    [InlineData("word in a tag")]
    [InlineData("tag name only")]
    [InlineData("accented letters")]
    [InlineData("credential tag, long word")]
    [InlineData("long word")]
    [InlineData("long dotted word")]
    [InlineData("long hyphenated word")]
    [InlineData("many colons")]
    public void Redact_FourThousandCharactersOfOneWord_IsFastAndNotRedactedAway(string shape)
    {
        var input = shape switch
        {
            "word in a tag" => "<a " + new string('b', 3000) + ">",
            "tag name only" => "<p " + new string('x', 3990),
            "accented letters" => new string('é', 3900),
            "credential tag, long word" => "<add key=\"ApiKey\" " + new string('b', 3900),
            "long word" => new string('a', 4000),
            "long dotted word" => string.Concat(Enumerable.Repeat("a.", 2000)),
            "long hyphenated word" => string.Concat(Enumerable.Repeat("a-", 2000)),
            _ => string.Concat(Enumerable.Repeat("a:", 2000)),
        };
        MessageRedaction.Redact(input); // warm

        var watch = Stopwatch.StartNew();
        var result = MessageRedaction.Redact(input);

        Assert.True(watch.ElapsedMilliseconds < 100, $"{shape}: {watch.ElapsedMilliseconds} ms");
        Assert.NotEqual("[redacted]", result);
    }

    [Fact]
    public void Redact_PasswordThenCutExpoToken_LeavesNoPartOfTheToken()
    {
        var text = "password=" + new string('A', 3954) + " ExponentPushToken[AbCdEfGh1234567890xyz]";

        Assert.DoesNotContain("AbCd", MessageRedaction.Redact(text));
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
