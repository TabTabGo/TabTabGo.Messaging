using TabTabGo.Messaging.Exceptions;
using TabTabGo.Messaging.TestKit;

namespace TabTabGo.Messaging.Tests;

/// <summary>Redaction replaces only the secret value and keeps the shape of JSON and key=value text.</summary>
public class RedactionJsonShapeTests : OfflineTest
{
    [Theory]
    [InlineData("{\"password\":\"hunter2\",\"user\":\"a\"}", "{\"password\":\"[secret]\",\"user\":\"a\"}")]
    [InlineData("{\"user\":\"a\",\"api_key\":\"abc def\"}", "{\"user\":\"a\",\"api_key\":\"[secret]\"}")]
    [InlineData("password=hunter2&x=1", "password=[secret]&x=1")]
    [InlineData("password: hunter2", "password: [secret]")]
    [InlineData("'token': 'abc def', next", "'token': '[secret]', next")]
    [InlineData("{\"token\":12345678}", "{\"token\":[secret]}")]
    public void Redact_KeepsTheShape_ReplacesOnlyTheValue(string input, string expected) =>
        Assert.Equal(expected, MessageRedaction.Redact(input));
}
