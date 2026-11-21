// SHARED FILE: byte-identical on the v8, v10 and v11 lines. It pins ONE credential-name expression in MessageRedaction: if a line
// changes the expression, this file changes with it everywhere, so the lines cannot drift apart (architect parity corpus, 96 cases).
// It uses only xunit 2 and 3 common API and the internal MessageRedaction (InternalsVisibleTo the unit test assembly).
using TabTabGo.Messaging.Exceptions;

namespace TabTabGo.Messaging.Tests;

public class RedactionParityTests
{
    public static IEnumerable<object[]> Corpus() => Cases.Select(c => new object[] { c.Input, c.Expected });

    private static readonly (string Input, string Expected)[] Cases =
    {
        ("password=hunter2 next", "password=[secret] next"),
        ("pwd: 'a b' rest", "pwd: '[secret]' rest"),
        ("passwd=\"x y\"", "passwd=\"[secret]\""),
        ("client_secret=abc123", "client_secret=[secret]"),
        ("clientSecret=abc123", "clientSecret=[secret]"),
        ("Client-Secret: abc123", "Client-Secret: [secret]"),
        ("refresh_token=rt123", "refresh_token=[secret]"),
        ("access_token=at123", "access_token=[secret]"),
        ("id_token=it123", "id_token=[secret]"),
        ("x-api-key: k123", "x-api-key: [secret]"),
        ("api_key=k1", "api_key=[secret]"),
        ("ApiKey=KEY1", "ApiKey=[secret]"),
        ("db_password=p", "db_password=[secret]"),
        ("private_key=-----BEGINKEY", "private_key=[secret]"),
        ("privateKey=pk1", "privateKey=[secret]"),
        ("secret_access_key=s1", "secret_access_key=[secret]"),
        ("AWS_SECRET_ACCESS_KEY=s2", "AWS_SECRET_ACCESS_KEY=[secret]"),
        ("AccountKey=Zm9vYmFy==;EndpointSuffix=core.windows.net", "AccountKey=[secret]"),
        ("DefaultEndpointsProtocol=https;AccountName=acct;AccountKey=Zm9vYmFyYmF6cXV4==;EndpointSuffix=core.windows.net", "DefaultEndpointsProtocol=https;AccountName=acct;AccountKey=[secret]"), // gitleaks:allow
        ("SharedAccessKey=abc=;", "SharedAccessKey=[secret]"),
        ("SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=abcdef=", "SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=[secret]"),
        ("https://acct.queue.core.windows.net/q?sv=2021-08-06&sig=AbCdEf%2Bgh&se=2026", "https://acct.queue.core.windows.net/q?sv=[number]&sig=[secret]"),
        ("sig=AbC", "sig=[secret]"),
        ("signature=abcdef", "signature=[secret]"),
        ("x_sig=abc", "x_sig=[secret]"),
        ("url_sig=abc", "url_sig=[secret]"),
        ("design=modern", "design=modern"),
        ("signature verified", "signature verified"),
        ("tokenizer=bpe", "tokenizer=bpe"),
        ("token_count=5", "token_count=5"),
        ("password_hash=abc", "password_hash=abc"),
        ("secretary=jane", "secretary=jane"),
        ("secret=s3", "secret=[secret]"),
        ("{\"password\":\"p\\\"w}d\",\"x\":1}", "{\"password\":\"[secret]\",\"x\":1}"),
        ("{\"token\":ab}c]d,\"n\":2}", "{\"token\":[secret],\"n\":2}"),
        ("{\"client_secret\":\"cs1\",\"grant_type\":\"x\"}", "{\"client_secret\":\"[secret]\",\"grant_type\":\"x\"}"),
        ("{\"refresh_token\": \"rt1\"}", "{\"refresh_token\": \"[secret]\"}"),
        ("{'private_key': 'pk'}", "{'private_key': '[secret]'}"),
        ("{\"signature\":\"sg1\"}", "{\"signature\":\"[secret]\"}"),
        ("{\"sig\":\"sg2\"}", "{\"sig\":\"[secret]\"}"),
        ("password=se}c]r)e>t&x=1 next", "password=[secret] next"),
        ("password=\"abc def ghi", "password=\"[secret]\""),
        ("password='abc def ghi\nnext line", "password='[secret]'\nnext line"),
        ("token=\"unterminated\nline two", "token=\"[secret]\"\nline two"),
        ("Authorization: Basic dXNlcjpwYXNz", "Authorization: Basic [secret]"),
        ("Authorization: Basic abcdefghijkl", "Authorization: Basic [secret]"),
        ("Authorization: Basic abc", "Authorization: Basic [secret]"),
        ("authorization: basic Zm9vOmJhcg==", "Authorization: Basic [secret]"),
        ("Basic auth is not configured", "Basic auth is not configured"),
        ("Basic dXNlcjpwYXNzd29yZA==", "Basic [secret]"),
        ("Bearer eyJhbGciOi.x.y", "Bearer [secret]"),
        ("Bearer: eyJhbGciOi.x.y", "Bearer [secret]"),
        ("{\"t\\u006fken\":\"p1\",\"n\":1}", "{\"t\\u006fken\":\"[secret]\",\"n\":1}"),
        ("{\"to\\u006ben_count\":5}", "{\"to\\u006ben_count\":5}"),
        ("Bearer:eyJhbGciOi.x.y", "Bearer [secret]"),
        ("Bearer=eyJhbGciOi.x.y", "Bearer [secret]"),
        ("Bearer abc!def", "Bearer [secret]"),
        ("{\"auth\":\"Bearer abc!def\",\"n\":1}", "{\"auth\":\"Bearer [secret]\",\"n\":1}"),
        ("{\\\"password\\\":\\\"X\\\"}", "{\\\"password\\\":\\\"[secret]\\\"}"),
        ("{\\\"password\\\":\\\"a,b c\\\",\\\"n\\\":1}", "{\\\"password\\\":\\\"[secret]\\\",\\\"n\\\":1}"),
        ("{\\\"token_count\\\":5,\\\"name\\\":\\\"bob\\\"}", "{\\\"token_count\\\":5,\\\"name\\\":\\\"bob\\\"}"),
        ("{\\\"\\\\u0070assword\\\":\\\"X\\\"}", "{\\\"\\\\u[number]assword\\\":\\\"[secret]\\\"}"),
        ("{\"\\\\u0070assword\":\"V\"}", "{\"\\\\u[number]assword\":\"[secret]\"}"),
        // Embedded JSON: a secret holding a quote, ending in a backslash, holding an escaped newline: nothing of it survives.
        ("{\\\"password\\\":\\\"p\\\\\\\"w\\\",\\\"n\\\":1}", "{\\\"password\\\":\\\"[secret]\\\",\\\"n\\\":1}"),
        ("{\\\"password\\\":\\\"x\\\\\\\\\\\",\\\"n\\\":1}", "{\\\"password\\\":\\\"[secret]\\\",\\\"n\\\":1}"),
        ("{\\\"password\\\":\\\"a\\\\nb\\\\\\\"c\\\\\\\\\\\",\\\"n\\\":1}", "{\\\"password\\\":\\\"[secret]\\\",\\\"n\\\":1}"),
        // A plain (non-credential) key never swallows its value: a credential nested in it, or following a quote the value cannot close, is still masked.
        ("{\\\"error\\\":{\\\"password\\\":\\\"Qx7aa\\\"}}", "{\\\"error\\\":{\\\"password\\\":\\\"[secret]\\\"}}"),
        ("{\\\"a\\\":1,\\\"data\\\":{\\\"x\\\":{\\\"client_secret\\\":\\\"Qx7aa\\\"}}}", "{\\\"a\\\":1,\\\"data\\\":{\\\"x\\\":{\\\"client_secret\\\":\\\"[secret]\\\"}}}"),
        ("{\\\"note\\\":\\\"x\\\\\\\"y\\\",\\\"password\\\":\\\"p\\\"}", "{\\\"note\\\":\\\"x\\\\\\\"y\\\",\\\"password\\\":\\\"[secret]\\\"}"),
        ("{\\\"note\\\":\\\"abc, \\\"password\\\":\\\"p\\\"}", "{\\\"note\\\":\\\"abc, \\\"password\\\":\\\"[secret]\\\"}"),
        // A four-digit escape in a key is rewritten by the digit-run rule (cosmetic: the value is still masked).
        ("{\"\\u0074oken\":\"p1\"}", "{\"\\u[number]oken\":\"[secret]\"}"),
        ("key SG.abcdefghij.klmnopqrstu", "key [secret]"),
        ("ExponentPushToken[xxxxYYYY] DeviceNotRegistered", "ExponentPushToken[redacted] DeviceNotRegistered"),
        ("HTTP/1.1 500 Internal Server Error", "HTTP/1.1 500 Internal Server Error"),
        ("SDK 8.0.400 failed", "SDK 8.0.400 failed"),
        ("Your verification code: 482913", "Your verification code: [number]"),
        ("Your code 7731 expires", "Your code [number] expires"),
        ("call +971 50 123 4567 now", "call [number] now"),
        ("send to bob@example.org now", "send to [email] now"),
        ("Twilio 21211: 'To' +15551234567 is not valid", "Twilio [number]: 'To' [number] is not valid"),
        ("The server returned 404 for queue orders", "The server returned 404 for queue orders"),
        ("error: invalid_token", "error: invalid_token"),
        ("Invalid token: expired", "Invalid token: [secret]"),
        ("token expired at 10:30", "token expired at 10:30"),
        ("password reset required", "password reset required"),
        ("secret: ", "secret: "),
        ("api-key=", "api-key="),
        ("{\\\"a\\u0062\\\": {\\\"password\\\": \\\"Qx7aa\\\"}}", "{\\\"a\\u[number]\\\": {\\\"password\\\": \\\"[secret]\\\"}}"),
        ("{\\\"a\\u0062\\\":{\\\"password\\\":\\\"Qx7aa\\\"}}", "{\\\"a\\u[number]\\\":{\\\"password\\\":\\\"[secret]\\\"}}"),
        ("{\\\"\\u0627\\u0633\\u0645\\\": {\\\"password\\\": \\\"Qx7aa\\\"}}", "{\\\"\\u[number]\\u[number]\\u[number]\\\": {\\\"password\\\": \\\"[secret]\\\"}}"),
        ("{\"\\u0627\\u0633\\u0645\": {\"password\": \"Qx7aa\"}}", "{\"\\u[number]\\u[number]\\u[number]\": {\"password\": \"[secret]\"}}"),
        ("{\\\"u\\\": {\\\"s\\u0074\\\": {\\\"secret\\\": \\\"Qx7aa\\\"}}}", "{\\\"u\\\": {\\\"s\\u[number]\\\": {\\\"secret\\\": \\\"[secret]\\\"}}}"),
        ("{\\\"u\\\":{\\\"s\\u0074\\\":{\\\"secret\\\":\\\"Qx7aa\\\"}}}", "{\\\"u\\\":{\\\"s\\u[number]\\\":{\\\"secret\\\":\\\"[secret]\\\"}}}"),
        ("{\"a\\u0062\":{\"p\\u0061ssword\":\"Qx7aa\"}}", "{\"a\\u[number]\":{\"p\\u[number]ssword\":\"[secret]\"}}"),
        ("{\"ab\":{\"password\":\"Qx7aa\"}}", "{\"ab\":{\"password\":\"[secret]\"}}"),
        ("{\"data\":{\"token\":\"Qx7aa\"}}", "{\"data\":{\"token\":\"[secret]\"}}"),
    };

    [Theory]
    [MemberData(nameof(Corpus))]
    public void Redact_MatchesTheSharedCorpus(string input, string expected) =>
        Assert.Equal(expected, MessageRedaction.Redact(input));

    [Fact]
    public void TheCorpusHasTheArchitectsNinetySixCases() => Assert.Equal(96, Cases.Length);
}
