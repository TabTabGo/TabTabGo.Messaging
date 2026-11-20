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
}
