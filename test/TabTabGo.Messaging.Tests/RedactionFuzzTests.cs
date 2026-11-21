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
    public const int Variants = 6000;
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
        // XML elements, namespaced, CDATA
        "<Password>{0}</Password>", "<ns:ApiKey>{0}</ns:ApiKey>", "<Password><![CDATA[{0}]]></Password>", "<wsse:Password Type=\"x\">{0}</wsse:Password>",
        "<Smtp.Password>{0}</Smtp.Password>", "<ApiKey> {0} </ApiKey>",
        // attribute pairs, both orders and quote kinds, unquoted, child and text content
        "<add key=\"ApiKey\" value=\"{0}\"/>", "<add value=\"{0}\" key=\"ApiKey\"/>", "<add key='ApiKey' value='{0}'/>", "<param name='password' value='{0}'/>",
        "<add key=\"ApiKey\" value={0}/>", "<add key=\"ApiKey\" value=\"a>b{0}\"/>",
        "<setting name=\"client_secret\" serializeAs=\"String\"><value>{0}</value></setting>", "<entry key=\"password\">{0}</entry>", "<Password value=\"{0}\"/>",
        "<entry k=\"password\" v=\"{0}\"/>", "<Header name=\"Authorization\" value=\"Token {0}\"/>",
    };

    private static readonly string[] Prefixes =
    {
        string.Empty, "error: ", "prose words here. ", "\n", "\"", "'", "<b>", "<div class=\"a\"> ", "<add key=\"x\" value=\"a ", "<a \" ",
        "failed with code 21211 ", "<![CDATA[", "<!-- c --> ", "x=1; ", "] ", "} ", "\t", "<a x='1' y=\"2\"> ", "<p>",
    };

    private static readonly string[] Suffixes =
    {
        string.Empty, " trailing prose", "\n", "\"", "'", "</div>", " <add key=\"x\" value=\"1\"/>", "]]>", "; code 5", "<b>", "\nnext line", " />",
    };

    private static string Secret(Random random)
    {
        var chars = new char[random.Next(12, 25)];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[random.Next(Alphabet.Length)];
        }

        var capital = random.Next(chars.Length);
        var digit = (capital + 1 + random.Next(chars.Length - 1)) % chars.Length;
        chars[capital] = (char)('A' + random.Next(26));
        chars[digit] = (char)('0' + random.Next(10));
        return new string(chars);
    }

    /// <summary>The reason a combination is a documented residual (README residual-risk block), or an empty string.</summary>
    private static string DocumentedResidual(string shape, string prefix, string suffix)
    {
        // (none yet)
        return string.Empty;
    }

    [Fact]
    public void Redact_PlantedSecrets_NeverSurvive_InAnyCoveredShapeWithNoise()
    {
        var random = new Random(20261122);
        var failures = new List<string>();
        var excluded = 0;
        for (var i = 0; i < Variants; i++)
        {
            var shape = Shapes[random.Next(Shapes.Length)];
            var prefix = Prefixes[random.Next(Prefixes.Length)];
            var suffix = Suffixes[random.Next(Suffixes.Length)];
            if (DocumentedResidual(shape, prefix, suffix).Length > 0)
            {
                excluded++;
                continue;
            }

            var secret = Secret(random);
            var input = prefix + shape.Replace("{0}", secret) + suffix;

            var result = MessageRedaction.Redact(input);

            if (result.Contains(secret) || result.Contains(secret.Substring(0, 8)) || result.Length > MessageRedaction.MaxLength + 3)
            {
                failures.Add(input.Replace("\n", "\\n").Replace("\t", "\\t") + "   =>   " + result.Replace("\n", "\\n"));
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {Variants} variants leaked ({excluded} excluded):\n" + string.Join("\n", failures.Distinct().Take(40)));
    }
}
