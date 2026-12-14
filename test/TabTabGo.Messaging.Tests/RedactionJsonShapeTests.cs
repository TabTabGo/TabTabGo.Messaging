using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Redaction replaces only the secret value and keeps the shape of JSON and key=value text.</summary>
public class RedactionJsonShapeTests : OfflineTest
{
    [Theory]
    [InlineData("{\"password\":\"hunter2\",\"user\":\"a\"}", "{\"password\":\"[secret]\",\"user\":\"a\"}")]
    [InlineData("{\"user\":\"a\",\"api_key\":\"abc def\"}", "{\"user\":\"a\",\"api_key\":\"[secret]\"}")]
    [InlineData("password=hunter2 next", "password=[secret] next")]
    [InlineData("password: hunter2", "password: [secret]")]
    [InlineData("'token': 'abc def', next", "'token': '[secret]', next")]
    [InlineData("{\"token\":12345678}", "{\"token\":[secret]}")]
    public void Redact_KeepsTheShape_ReplacesOnlyTheValue(string input, string expected) =>
        Assert.Equal(expected, MessageRedaction.Redact(input));

    // A secret must never survive partially: whatever it contains, nothing of it is left. When in doubt more is masked.
    [Theory]
    [InlineData("password=Zq9}Xk4 rest", "Xk4")]
    [InlineData("token=abc}def}", "def")]
    [InlineData("password=ab]cd", "cd")]
    [InlineData("pwd=ab)cd rest", "cd")]
    [InlineData("secret=Zq9&Xk4=1", "Xk4")]
    [InlineData("secret=Zq9>Xk4", "Xk4")]
    [InlineData("GET /x?api_key=Zq9}Xk4&x=1 HTTP/1.1", "Xk4")]
    [InlineData("{\"password\":\"p\\\"w}x]y\",\"user\":\"a\"}", "w}x")]
    [InlineData("{\"token\":\"Zq9}Xk4\"}", "Xk4")]
    [InlineData("{\"token\":Zq9}Xk4}", "Xk4")]
    [InlineData("'password'='ab\\'cd ef'", "cd")]
    [InlineData("password=\"ab cd\\\"ef gh\"", "gh")]
    public void Redact_NeverLeavesAPartOfTheSecret(string input, string fragment) =>
        Assert.DoesNotContain(fragment, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_JsonOutsideTheSecret_IsKept() =>
        Assert.StartsWith("{\"user\":\"a\",\"password\":\"[secret]\"", MessageRedaction.Redact("{\"user\":\"a\",\"password\":\"p\\\"w}x\",\"n\":1}"));

    // R23 (a): compound credential names, where \b does not fire after '_' and '-' only matters at the name's start.
    [Theory]
    [InlineData("client_secret=Zq9Xk4", "Zq9Xk4")]
    [InlineData("refresh_token: Zq9Xk4", "Zq9Xk4")]
    [InlineData("access_token=Zq9Xk4&x=1", "Zq9Xk4")]
    [InlineData("AccountKey=Zq9Xk4==;EndpointSuffix=core.windows.net", "Zq9Xk4")]
    [InlineData("SharedAccessKey=Zq9Xk4", "Zq9Xk4")]
    [InlineData("GET /x?sig=Zq9Xk4&se=2030", "Zq9Xk4")]
    [InlineData("clientSecret=Zq9Xk4", "Zq9Xk4")]
    [InlineData("Client-Secret: Zq9Xk4", "Zq9Xk4")]
    [InlineData("CLIENT_SECRET=Zq9Xk4", "Zq9Xk4")]
    [InlineData("{\"client_secret\":\"Zq9Xk4\",\"user\":\"a\"}", "Zq9Xk4")]
    [InlineData("{\"clientSecret\":\"Zq9Xk4\"}", "Zq9Xk4")]
    [InlineData("{\"refreshToken\":Zq9Xk4}", "Zq9Xk4")]
    [InlineData("{\"signature\":\"Zq9Xk4\"}", "Zq9Xk4")]
    public void Redact_CompoundCredentialNames(string input, string secret) =>
        Assert.DoesNotContain(secret, MessageRedaction.Redact(input));

    [Theory]
    [InlineData("design=Zq9Xk4")]
    [InlineData("The tokenizer failed at step two")]
    [InlineData("signature check failed")]
    public void Redact_OrdinaryTextWithSimilarWords_IsKept(string input) =>
        Assert.Equal(input, MessageRedaction.Redact(input));

    // R23 (b): an unterminated quote masks to the end of the line.
    [Theory]
    [InlineData("password=\"abc def ghi", "def")]
    [InlineData("password='abc def ghi", "ghi")]
    [InlineData("{\"password\":\"abc def ghi", "def")]
    public void Redact_UnterminatedQuote_MasksToTheEndOfTheLine(string input, string leaked) =>
        Assert.DoesNotContain(leaked, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_UnterminatedQuote_KeepsTheNextLine() =>
        Assert.EndsWith("next line ok", MessageRedaction.Redact("password=\"abc def\nnext line ok"));

    // R23 (c): an all-lower-case token after Authorization: Basic (no digit, no upper-case letter).
    [Theory]
    [InlineData("Authorization: Basic dxnlcjpwyxnzzzzz", "dxnlcjpwyxnzzzzz")]
    [InlineData("authorization: basic dxnlcjpwyxnzzzzz rejected", "dxnlcjpwyxnzzzzz")]
    public void Redact_AuthorizationBasic_LowerCaseToken(string input, string token) =>
        Assert.DoesNotContain(token, MessageRedaction.Redact(input));
}
