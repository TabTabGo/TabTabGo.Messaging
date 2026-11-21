// SHARED FILE: byte-identical on the v8, v10 and v11 lines (next to RedactionParityTests.cs). A deterministic property test of the redaction filter.
// It uses only xunit 2 and 3 common API and the internal MessageRedaction.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TabTabGo.Messaging.Exceptions;

namespace TabTabGo.Messaging.Tests;

/// <summary>
/// Plants a random secret (12-24 alphanumeric characters with at least one digit and one capital) in every credential shape the README lists as
/// covered, surrounds it with random noise (prose, extra tags, stray quotes, new lines, other attributes) and asserts that the secret, and its first
/// eight characters, never appear in the redacted text, and that the text never exceeds the cap. Fixed seed: a failure is reproducible.
/// A shape that is a documented residual is excluded from the generator by name, in <see cref="DocumentedResidual"/>, with the reason.
/// </summary>
public class RedactionFuzzTests
{
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    // {0} is the planted secret.
    private static readonly string[] Shapes =
    {
        // JSON, plain and serialised into a string
        "{\"password\":\"{0}\"}", "{\"token\":\"{0}\",\"n\":1}", "{\"api_key\": \"{0}\"}", "{\"subscription_key\":\"{0}\"}", "{\"subscriptionkey\":\"{0}\"}",
        "{\"spring.mail.password\":\"{0}\"}", "{\"Smtp:Password\":\"{0}\"}", "{\"client_secret\":\"{0}\",\"grant_type\":\"x\"}", "{'password': '{0}'}",
        "{\\\"password\\\":\\\"{0}\\\"}", "{\\\"a.b.secret_key\\\":\\\"{0}\\\",\\\"n\\\":1}", "{\"Authorization\":\"Token {0}\"}",
        // query strings and key=value text, URL-encoded separators
        "?sv=1&sig={0}&se=2", "?x=1&client_secret={0}", "?x=1%26sig%3D{0}", "password%3D{0}&x=1", "?X-Amz-Signature={0}&X-Amz-Date=1", "password={0}",
        "pwd: {0}", "masterkey={0}", "passphrase={0}", "SG.{0}.{0}", "ExponentPushToken[{0}]",
        // headers
        "Authorization: Bearer {0}", "Authorization: Basic {0}", "Authorization: Token {0}", "Authorization: Digest username=\"a\", response=\"{0}\"",
        "Authorization: Foo {0}", "Authorization: Foo invalid {0}", "Authorization: Api-Key {0}", "Authorization: GoogleLogin auth={0}", "Authorization: AWS {0}",
        "Authorization: Token: {0}", "Authorization: \"Token {0}\"", "Authorization: Token {0}, Digest response=\"{0}\"", "Ocp-Apim-Subscription-Key: {0}",
        "x-functions-key: {0}",
        "Authorization: Token abcd Authorization: Token {0}", "Proxy-Authorization: Basic Zm9vOmJhcg== Authorization: Token {0}",
        "GET /x Authorization: Bearer abc Host: h Authorization: ApiKey {0}", "expected Authorization: Bearer <token> but got: Authorization: Token {0}",
        "{\"Authorization\":\"Token {0}\"}", "{\"Authorization\":\"ApiKey {0}\",\"x\":1}", "{\"Proxy-Authorization\":\"Basic {0}\"}",
        "Authorization: Token abc, Digest response=\"{0}\"", "Authorization: Token abcd, X-Custom: {0}",
        "Authorization: Bearer a, x-request-id: 5f3a, X-Other: {0}, retry-after: 5", "Authorization: Bearer abc, Foo: {0}, Bar: bar2",
        "<Authorization>\n  Key {0}\n</Authorization>", "<h:Authorization>\nAWS {0}\n</h:Authorization>", "<Authorization><![CDATA[Token {0}]]></Authorization>",
        "<Authorization>\n<![CDATA[Token {0}]]>\n</Authorization>", "<Authorization>\r\n    Token {0}\r\n</Authorization>", "<Proxy-Authorization>\n{0}\n</Proxy-Authorization>",
        "<Authorization>Token\n{0}</Authorization>", "Bearer {0}</Authorization><setting name=\"Password\"><value>{0}</value></setting>",
        "Bearer {0}<property name=\"password\">\n<string>{0}</string></property>",
        "Authorization: Token\n{0}",
        "<setting name=\"Password\"><!-- c --><value>{0}</value></setting>", "<setting name=\"Password\"><![CDATA[]]><value>{0}</value></setting>", "<setting name=\"Password\"><!-- a --><!-- b --><value>{0}</value></setting>", "<setting name=\"Password\"><![CDATA[x]]><!-- c --><value>{0}</value></setting>", "<setting name=\"Password\"><a><b>{0}</b></a></setting>", "<s:setting name=\"Password\"><!-- c --><s:value><s:x>{0}</s:x></s:value></s:setting>", "<setting name=\"Password\"><value>{0}", "<setting name=\"Password\"><value>a</value><value>{0}</value></setting>",
        "{\\\"Authorization\\\":\\\"Token a'{0}\\\"}", "{\\\"Authorization\\\":\\\"Token a\\\\\\\"{0}\\\"}", "{\\\"Authorization\\\":\\\"Token a\\\\\\\\\\\\\\\"{0}\\\"}", "{\\\\\\\"Authorization\\\\\\\":\\\\\\'Token {0}\\\\\\'}", "{\\\"Proxy-Authorization\\\":\\\"Basic a'{0}\\\"}", "{\\\"Authorization\\\":\\\"Token [secret] {0}\\\"}", "{\\\"Authorization\\\":\\\"Token a [secret] {0}\\\"}", "{\\\"Authorization\\\":\\\"Token x\\\\\\\"[secret]y\\\\\\\" {0}\\\"}",
        "Authorization: Bearer a, message: Bearer {0}", "Authorization: Bearer a, error: Token {0}", "Authorization: Bearer a, status: {0}",
        "Authorization: Bearer a, x-request-id: 5f3a {0}", "Authorization: Bearer a, x-request-id: {0}", "Authorization: Bearer a, retry-after: {0}",
        "Authorization: Bearer a, content-type: {0}", "Authorization: Bearer a, content-type: x/{0}",
        "Authorization: Bearer a, content-type: multipart/form-data; boundary={0}", "Authorization: Bearer a, content-type: application/json; boundary={0}", "Authorization: Bearer a, date: {0}", "Authorization: Bearer a, traceparent: {0}", "Authorization: Bearer a, cf-ray: {0}",
        "Authorization: Bearer a, content-length: {0}", "Authorization: Bearer a, content-type: application/json, Host: {0}", "Authorization: Foo invalid Token {0}",
        // XML elements, namespaced, CDATA
        "<Password>{0}</Password>", "<ns:ApiKey>{0}</ns:ApiKey>", "<Password><![CDATA[{0}]]></Password>", "<wsse:Password Type=\"x\">{0}</wsse:Password>",
        "<Smtp.Password>{0}</Smtp.Password>", "<ApiKey> {0} </ApiKey>",
        // attribute pairs, both orders and quote kinds, unquoted, child and text content
        "<add key=\"ApiKey\" value=\"{0}\"/>", "<add value=\"{0}\" key=\"ApiKey\"/>", "<add key='ApiKey' value='{0}'/>", "<param name='password' value='{0}'/>",
        "<add key=\"ApiKey\" value={0}/>", "<add key=\"ApiKey\" value=\"a>b{0}\"/>",
        "<setting name=\"client_secret\" serializeAs=\"String\"><value>{0}</value></setting>", "<entry key=\"password\">{0}</entry>", "<Password value=\"{0}\"/>",
        "<entry k=\"password\" v=\"{0}\"/>", "<Header name=\"Authorization\" value=\"Token {0}\"/>",
        "<add name=\"Proxy-Authorization\" value=\"Token {0}\"/>", "<Authorization>Token {0}</Authorization>", "<h:Authorization>Token {0}</h:Authorization>",
        "<Header Name=\"Authorization\">Token {0}</Header>", "<add x:key=\"secret\" value=\"{0}\"/>", "<add key=\"Password\" value=\"a<b> {0}\"/>",
        "<add key=\"Password\" value=\"<![CDATA[{0}]]>\"/>", "<add name=Password/ value={0}/>", "<Password><!---->{0}</Password>",
        "<Password><![CDATA[]]>{0}</Password>", "<property name=\"Password\"><string>{0}</string></property>",
        "{\\\\\\\"password\\\\\\\":\\\\\\\"{0}\\\\\\\"}", "{\\\\\\\"Authorization\\\\\\\":\\\\\\\"Token {0}\\\\\\\"}", "<entry key=\"password\"><![CDATA[{0}]]></entry>", "<s:add s:key=\"password\" s:value=\"{0}\"/>", "<s:setting name=\"Password\"><s:value>{0}</s:value></s:setting>", "<item><key>password</key><value>{0}</value></item>", "<Name>Password</Name><Value>{0}</Value>", "<setting name=\"Password\"><!-- c -->{0}</setting>", "<setting name=\"Password\"><![CDATA[{0}]]></setting>", "<setting name=\"Password\"><value><![CDATA[{0}]]></value></setting>", "<setting name=\"Password\"><value><!-- c -->{0}</value></setting>",
        "<add x:Key=\"password\" value=\"{0}\"/>", "<add value=\"a<{0}\" key=\"password\"/>", "<ns:signature>{0}</ns:signature>", "{\"Smtp:pass\":\"{0}\"}", "<add ns:name=\"ApiKey\" value=\"{0}\"/>", "<add key=\"password\" value=\"Pa<{0}\"/>",
    };

    private static readonly string[] Prefixes =
    {
        string.Empty, "error: ", "prose words here. ", "Authorization: Token\n", "Authorization: ApiKey\n", "\n", "\"", "'", "<b>", "<div class=\"a\"> ", "<add key=\"x\" value=\"a ", "<a \" ",
        "failed with code 21211 ", "<![CDATA[", "<!-- c --> ", "x=1; ", "] ", "} ", "\t", "<a x='1' y=\"2\"> ", "<p>",
    };

    private static readonly string[] Suffixes =
    {
        string.Empty, ";", ")", "}", "]", ">", ",", ".", "/", " trailing prose", "\n", "\"", "'", "</div>", " <add key=\"x\" value=\"1\"/>", "]]>", "; code 5", "<b>", "\nnext line", " />",
    };

    // Secret alphabets: 0 mixed (always a digit and a capital), 1 lower-case letters only, 2 upper-case letters only, 3 lower-case letters and a digit,
    // 4 lower-case hex of 32 to 64 characters (a key or an HMAC).
    private const int Alphabets = 5;

    private static string Secret(Random random, int alphabet)
    {
        var chars = new char[alphabet == 4 ? random.Next(32, 65) : random.Next(12, 25)];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = alphabet switch
            {
                4 => "0123456789abcdef"[random.Next(16)],
                1 => (char)('a' + random.Next(26)),
                2 => (char)('A' + random.Next(26)),
                3 => (char)('a' + random.Next(26)),
                _ => Alphabet[random.Next(Alphabet.Length)],
            };
        }

        if (alphabet == 0)
        {
            var capital = random.Next(chars.Length);
            var digit = (capital + 1 + random.Next(chars.Length - 1)) % chars.Length;
            chars[capital] = (char)('A' + random.Next(26));
            chars[digit] = (char)('0' + random.Next(10));
        }
        else if (alphabet == 3)
        {
            chars[random.Next(chars.Length)] = (char)('0' + random.Next(10));
        }

        return new string(chars);
    }

    // The shapes in which a letters-only secret of a single case is a documented residual (README residual-risk block): the credential is the third
    // token or later of an unknown-scheme Authorization value whose second token is a common English word. A secret that has a digit or mixed case is
    // masked there; a letters-only word under 20 characters cannot be told from prose. The same holds for a token that follows the kept value of an
    // identifier-valued header label (x-request-id: 5f3a {0}).
    private static readonly string[] LettersOnlyResidualShapes = { "Authorization: Foo invalid {0}", "Authorization: Bearer a, x-request-id: 5f3a {0}" };

    /// <summary>The reason a combination is a documented residual (README residual-risk block), or an empty string.</summary>
    private static string DocumentedResidual(string prefix, string shape, int alphabet, string secret)
    {
        // Only a letters-only single-case secret of FEWER than 20 characters: from 20 on it is masked in every glued form (quote, bracket, tag, punctuation).
        if ((alphabet == 1 || alphabet == 2) && secret.Length < 20 && Array.IndexOf(LettersOnlyResidualShapes, shape) >= 0)
        {
            return "a letters-only secret of one case after a prose word in an Authorization value";
        }

        // A scheme alone at the end of a line masks the WHOLE next line (fail closed), so a credential element that STARTS on that line with its value on the
        // line after it loses its start tag with the line (README residual, an Authorization header value also runs to the end of its line).
        if (prefix.StartsWith("Authorization: ", StringComparison.Ordinal) && prefix.EndsWith("\n", StringComparison.Ordinal) && shape.StartsWith("Bearer ", StringComparison.Ordinal)
            && shape.Contains('<') && shape.Contains('\n'))
        {
            return "a credential element that starts on the line a dangling scheme masks, with its value on the next line";
        }

        return string.Empty;
    }

    /// <summary>Every shape x prefix x suffix x secret alphabet, in a fixed order with a fixed seed.</summary>
    [Fact]
    public void Redact_PlantedSecrets_NeverSurvive_InAnyCoveredShapeWithNoise()
    {
        var random = new Random(20261122);
        var failures = new List<string>();
        var variants = 0;
        var excluded = 0;
        foreach (var shape in Shapes)
        {
            foreach (var prefix in Prefixes)
            {
                foreach (var suffix in Suffixes)
                {
                    for (var alphabet = 0; alphabet < Alphabets; alphabet++)
                    {
                        var secret = Secret(random, alphabet);
                        if (DocumentedResidual(prefix, shape, alphabet, secret).Length > 0)
                        {
                            excluded++;
                            continue;
                        }

                        variants++;
                        var input = prefix + shape.Replace("{0}", secret) + suffix;

                        var result = MessageRedaction.Redact(input);

                        // "[redacted]" is a timeout: never a pass (a slow expression would hide behind the fail-closed answer).
                        if (result == "[redacted]" || result.Contains(secret) || result.Contains(secret.Substring(0, 8)) || result.Length > MessageRedaction.MaxLength + 3)
                        {
                            failures.Add(input.Replace("\n", "\\n").Replace("\t", "\\t") + "   =>   " + result.Replace("\n", "\\n"));
                        }
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {variants} variants leaked or timed out ({excluded} excluded as documented residuals):\n" + string.Join("\n", failures.Distinct().Take(40)));
        Assert.True(variants > 50_000, $"only {variants} variants ran");
    }

    // Serialised JSON at depths 1 to 6 (1, 3, 7, 15, 31, 63 backslashes before a quote) and far beyond (71, 127, 255, 1023), the run before the key, after it and
    // around the value all chosen independently (double serialisation produces unequal runs), for a plain, an underscore, a dotted name, Authorization and
    // Proxy-Authorization. Runs this long push the end of the value past the 4,000-character cap: the value is then never closed and is masked to the end.
    [Fact]
    public void Redact_SerialisedJsonAtEveryDepth_NeverLeaks()
    {
        var depths = new[] { 1, 3, 7, 15, 31, 63, 71, 127, 255, 1023 };
        var names = new[] { "password", "secret_key", "spring.mail.password", "Authorization", "Proxy-Authorization" };
        var random = new Random(20261123);
        var failures = new List<string>();
        var count = 0;
        foreach (var name in names)
        {
            foreach (var before in depths)
            {
                foreach (var after in depths)
                {
                    foreach (var around in depths)
                    {
                        count++;
                        var secret = Secret(random, 0);
                        var value = name.EndsWith("Authorization") ? "Token " + secret : secret;
                        var input = "{" + Quote(before) + name + Quote(after) + ":" + Quote(around) + value + Quote(around) + ",\"n\":1}";
                        var result = MessageRedaction.Redact(input);
                        if (result == "[redacted]" || result.Contains(secret) || result.Contains(secret.Substring(0, 8)))
                        {
                            failures.Add(before + "/" + after + "/" + around + " " + name + "   =>   " + result.Substring(0, Math.Min(result.Length, 80)));
                        }
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {count} leaked or timed out:\n" + string.Join("\n", failures.Take(30)));
    }

    // A secret that contains an escaped quote: at the same depth as the value's quotes, deeper, shallower; the closer may also have one backslash more or
    // fewer than the opening run, or be missing. Nothing of the secret's tail may survive.
    [Fact]
    public void Redact_EscapedValueWithAnEscapedQuoteInsideTheSecret_NeverLeaksItsTail()
    {
        var depths = new[] { 1, 3, 7, 15, 31, 63, 127, 255 };
        var failures = new List<string>();
        var count = 0;
        foreach (var name in new[] { "password", "Authorization", "Proxy-Authorization" })
        foreach (var depth in depths)
        {
            foreach (var inner in new[] { depth, depth * 2 + 1, Math.Max(1, depth - 2), depth + 1, 0 })
            {
                foreach (var closing in new[] { depth, depth + 1, 0 })
                {
                    count++;
                    var secret = "Ab12" + (inner == 0 ? "\"" : Quote(inner)) + "Zz98tailxyz";
                    var value = name == "password" ? secret : "Token " + secret;
                    var input = "{" + Quote(depth) + name + Quote(depth) + ":" + Quote(depth) + value + (closing == 0 ? string.Empty : Quote(closing)) + ",\"n\":1}";
                    var result = MessageRedaction.Redact(input);
                    if (result == "[redacted]" || result.Contains("Zz98tailxyz") || result.Contains("Zz98"))
                    {
                        failures.Add(name + " " + depth + "/" + inner + "/" + closing + "   =>   " + result.Substring(0, Math.Min(result.Length, 80)));
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {count} leaked:\n" + string.Join("\n", failures.Take(30)));
    }

    private static string Quote(int backslashes) => new string('\\', backslashes) + "\"";

    // Deep-escaped keys written with \uXXXX escapes (one character, several, all of them, upper-case hex; one, two or three backslashes before the u), at the
    // depths 1 to 6, symmetric and asymmetric, for every credential name and Authorization / Proxy-Authorization.
    [Fact]
    public void Redact_DeepEscapedKeysWithUnicodeEscapes_NeverLeak()
    {
        var depths = new[] { 1, 3, 7, 15, 31, 63 };
        var names = new[] { "password", "secret_key", "spring.mail.password", "Authorization", "Proxy-Authorization" };
        var random = new Random(20261124);
        var failures = new List<string>();
        var count = 0;
        foreach (var name in names)
        {
            for (var variant = 0; variant < 5; variant++)
            {
                foreach (var uRun in new[] { 1, 2, 3 })
                {
                    foreach (var before in depths)
                    {
                        foreach (var after in depths)
                        {
                            count++;
                            var key = EscapeName(name, variant, uRun);
                            var secret = Secret(random, 0);
                            var value = name.EndsWith("Authorization") ? "Token " + secret : secret;
                            var input = "{" + Quote(before) + key + Quote(after) + ":" + Quote(after) + value + Quote(after) + ",\"n\":1}";
                            var result = MessageRedaction.Redact(input);
                            if (result == "[redacted]" || result.Contains(secret) || result.Contains(secret.Substring(0, 8)))
                            {
                                failures.Add(before + "/" + after + " " + key + " =>  " + result.Substring(0, Math.Min(result.Length, 70)));
                            }
                        }
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {count} leaked or timed out:\n" + string.Join("\n", failures.Take(30)));
    }

    // 0: the first letter, 1: every second letter, 2: every letter, 3: every letter with upper-case hex, 4: the last letter. Letters only; '.', ':', '-' and '_' stay.
    private static string EscapeName(string name, int variant, int uRun)
    {
        var builder = new StringBuilder();
        var letter = 0;
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            var escape = char.IsLetter(c) && variant switch
            {
                0 => letter == 0,
                1 => letter % 2 == 0,
                4 => i == name.Length - 1,
                _ => true,
            };
            if (char.IsLetter(c))
            {
                letter++;
            }

            if (escape)
            {
                var hex = ((int)c).ToString(variant == 3 ? "X4" : "x4");
                builder.Append(new string('\\', uRun)).Append('u').Append(hex);
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>A deterministic sample of the generator (every shape, three prefixes, three suffixes, every alphabet) for the culture test.</summary>
    internal static IEnumerable<string> SampleInputs()
    {
        var random = new Random(20261125);
        foreach (var shape in Shapes)
        {
            foreach (var prefix in Prefixes.Take(3))
            {
                foreach (var suffix in Suffixes.Take(3))
                {
                    for (var alphabet = 0; alphabet < Alphabets; alphabet++)
                    {
                        yield return prefix + shape.Replace("{0}", Secret(random, alphabet)) + suffix;
                    }
                }
            }
        }
    }

    // Deep-escaped keys of 80 to 3,900 characters (the decode cap is 1,024) that end in a credential name and contain unicode escapes, at three depths:
    // the value is masked whatever the length of the key.
    [Fact]
    public void Redact_VeryLongDeepEscapedKeys_NeverLeak()
    {
        var random = new Random(20261126);
        var failures = new List<string>();
        var count = 0;
        foreach (var length in new[] { 80, 1_023, 1_024, 1_025, 2_000, 3_900 })
        {
            foreach (var name in new[] { "password", "secret_key", "Authorization" })
            {
                foreach (var depth in new[] { 1, 3, 7 })
                {
                    foreach (var escapes in new[] { false, true })
                    {
                        count++;
                        // Whole escape units, then plain letters up to the exact length; Authorization needs a separator before it (a.b.Authorization).
                        var separator = name == "Authorization" ? "." : string.Empty;
                        var padLength = length - name.Length - separator.Length;
                        var pad = new StringBuilder();
                        while (escapes && pad.Length + depth + 5 + 1 <= padLength)
                        {
                            pad.Append(new string('\\', depth)).Append("u0061").Append('a');
                        }

                        pad.Append('a', padLength - pad.Length);
                        var key = pad + separator + name;
                        var secret = Secret(random, 0);
                        var value = name == "Authorization" ? "Token " + secret : secret;
                        var input = "{" + Quote(depth) + key + Quote(depth) + ":" + Quote(depth) + value + Quote(depth) + "}";
                        var result = MessageRedaction.Redact(input);
                        if (result == "[redacted]" || result.Contains(secret) || result.Contains(secret.Substring(0, 8)))
                        {
                            failures.Add(length + " " + name + " d" + depth + " esc=" + escapes + "   =>   " + result.Substring(0, Math.Min(result.Length, 60)));
                        }
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {count} leaked or timed out:\n" + string.Join("\n", failures.Take(30)));
    }

    // A scheme / header with nothing credential-like after it on its line, so the NEXT line is the credential: 6 openers x 5 line endings (LF, CRLF, trailing
    // space and tab, a colon, an equals sign before the break) x 12 next-line forms x 5 secret alphabets x 3 endings of the text. The next line is masked whole
    // unless it starts a field (then the field's own rule masks the secret). Documented residual, kept out of the generator: a bare token followed by ": x"
    // (SECRET: x) counts as a header start, and a secret that follows a BLANK line is a line of its own.
    [Fact]
    public void Redact_ContinuationShapes_NeverLeak()
    {
        var openers = new[] { "Bearer", "Basic", "Authorization: Token", "Authorization: Bearer", "Authorization: Bot", "Authorization: ApiKey" };
        var endings = new[] { "\n", "\r\n", " \t\n", ":\n", "=\n" };
        var symbols = "!@^|[~$#*()%+/;,.\\=:'-";
        var random = new Random(20261127);
        var failures = new List<string>();
        var variants = 0;
        foreach (var opener in openers)
        {
            foreach (var ending in endings)
            {
                for (var form = 0; form < 12; form++)
                {
                    for (var alphabet = 0; alphabet < Alphabets; alphabet++)
                    {
                        foreach (var after in new[] { string.Empty, " trailing prose", "\nnext line" })
                        {
                            var secret = Secret(random, alphabet);
                            var line = form switch
                            {
                                0 => secret,
                                1 => secret + "!tail99",
                                2 => symbols[random.Next(symbols.Length)] + secret,
                                3 => secret + "%2Btail",
                                4 => "password=" + secret,
                                5 => "x-api-key: " + secret,
                                6 => "<add key=\"ApiKey\" value=\"" + secret + "\"/>",
                                7 => "{\"password\":\"" + secret + "\"}",
                                8 => "\n" + "password=" + secret, // a blank line, then a field
                                9 => "Authorization: Token " + secret,
                                10 => "\\\"password\\\":\\\"" + secret + "\\\"",
                                _ => new string((char)('a' + random.Next(26)), 1) + new string('q', 24) + secret.Substring(0, 6),
                            };
                            variants++;
                            var input = opener + ending + line + after;
                            var result = MessageRedaction.Redact(input);
                            var planted = form == 11 ? secret.Substring(0, 6) : secret;
                            if (result == "[redacted]" || result.Contains(planted) || (planted.Length >= 8 && result.Contains(planted.Substring(0, 8))))
                            {
                                failures.Add(input.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "   =>   " + result.Replace("\r", "\\r").Replace("\n", "\\n"));
                            }
                        }
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {variants} continuation variants leaked:\n" + string.Join("\n", failures.Distinct().Take(40)));
        Assert.Equal(6 * 5 * 12 * 5 * 3, variants);
    }
}
