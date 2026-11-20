using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>R23: compound credential names, unterminated quoted values and lower-case Basic tokens.</summary>
public class RedactionCompoundTests : OfflineTest
{
    // Compound names: "\b" does not fire after '_', so these survived in full before.
    [Theory]
    [InlineData("client_secret=Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("clientSecret=Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("Client-Secret: Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("CLIENT_SECRET=Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("refresh_token=Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("refreshToken: Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("access_token=Zq9Xk4abc&x=1", "Zq9Xk4abc")]
    [InlineData("AccountKey=Zq9Xk4abc==;EndpointSuffix=x", "Zq9Xk4abc")]
    [InlineData("SharedAccessKey=Zq9/Xk4abc=", "Zq9/Xk4abc")]
    [InlineData("AccessKey=Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("sig=Zq9Xk4abc%2Fx", "Zq9Xk4abc")]
    [InlineData("?sv=2020&sig=Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("db_password=Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("x-api-key: Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("secret_access_key=Zq9Xk4abc", "Zq9Xk4abc")]
    [InlineData("{\"client_secret\":\"Zq9 Xk4abc\"}", "Xk4abc")]
    [InlineData("{\"refreshToken\":\"Zq9Xk4abc\"}", "Zq9Xk4abc")]
    [InlineData("{\"AccountKey\": \"Zq9Xk4abc\"}", "Zq9Xk4abc")]
    [InlineData("{\"sig\":\"Zq9Xk4abc\"}", "Zq9Xk4abc")]
    [InlineData("{\"Client-Secret\":Zq9Xk4abc}", "Zq9Xk4abc")]
    public void Redact_MasksCompoundCredentialNames(string input, string secret) =>
        Assert.DoesNotContain(secret, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_CompoundName_KeepsTheKeyAndTheShape()
    {
        Assert.Equal("client_secret=[secret]", MessageRedaction.Redact("client_secret=abcdefgh"));
        Assert.Equal("{\"refreshToken\":\"[secret]\",\"user\":\"a\"}", MessageRedaction.Redact("{\"refreshToken\":\"abc def\",\"user\":\"a\"}"));
    }

    [Theory]
    [InlineData("The tokenizer failed at step two")]
    [InlineData("tokenizer: ok")]
    [InlineData("design: modern")]
    [InlineData("signature: valid")]
    [InlineData("password_hash is stored")]
    [InlineData("key=value")]
    public void Redact_OrdinaryTextWithSimilarWords_IsKept(string input) => Assert.Equal(input, MessageRedaction.Redact(input));

    // An unterminated quoted value cannot be bounded: it is masked to the end of the line (the next line is untouched).
    [Theory]
    [InlineData("password=\"abc def ghi", "def")]
    [InlineData("password='abc def ghi", "ghi")]
    [InlineData("{\"password\":\"abc def ghi", "def")]
    [InlineData("'token'='abc def", "def")]
    [InlineData("client_secret=\"abc def", "def")]
    public void Redact_UnterminatedQuotedValue_MasksToTheEndOfTheLine(string input, string fragment) =>
        Assert.DoesNotContain(fragment, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_UnterminatedQuotedValue_StopsAtTheLineEnd() =>
        Assert.Contains("next line stays", MessageRedaction.Redact("password=\"abc def\nnext line stays"));

    // Basic credentials, including a token with no digit and no upper-case letter.
    [Theory]
    [InlineData("authorization: basic abcdefghijklmnop", "abcdefghijklmnop")]
    [InlineData("Authorization: Basic dXNlcjpwYXNzd29yZA==", "dXNlcjpwYXNzd29yZA")]
    [InlineData("AUTHORIZATION=BASIC zxcvbnmasdfghjkl rest", "zxcvbnmasdfghjkl")]
    [InlineData("Authorization: Basic abcdefghijklmnop, other", "abcdefghijklmnop")]
    public void Redact_AuthorizationBasic_MasksTheToken(string input, string token) =>
        Assert.DoesNotContain(token, MessageRedaction.Redact(input));

    [Fact]
    public void Redact_LongIdentifiers_StayFast()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        MessageRedaction.Redact(new string('a', 3900) + "=x");
        MessageRedaction.Redact(string.Concat(Enumerable.Repeat("a-", 1900)) + "=x");
        MessageRedaction.Redact("password=\"" + new string('x', 3900));

        Assert.True(watch.ElapsedMilliseconds < 3000, $"took {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Redact_WordBasicInOrdinaryText_IsKept() => Assert.Equal("Basic setup failed", MessageRedaction.Redact("Basic setup failed"));
}
