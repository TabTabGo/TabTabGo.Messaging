using System.Text.RegularExpressions;

namespace TabTabGo.Messaging.Exceptions;

/// <summary>
/// Removes recipient identifiers and one-time codes from free text (provider error text, status lines) before it is kept on an
/// exception or written to a log (ADR 0005 section 6). Message bodies cannot be recognised in free text, so the
/// result is also cut to <see cref="MaxLength"/> characters.
/// </summary>
internal static class MessageRedaction
{
    /// <summary>The longest text kept after redaction.</summary>
    public const int MaxLength = 200;

    private const int MaxInput = 4000;
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(200);
    // Bearer tokens and SendGrid keys. A Bearer token is everything up to white space, a comma, a semicolon or a quote, whatever
    // characters it holds, so no tail of it survives; the separator may be white space, ':' or '=', with or without white space after it.
    // (Expo push tokens, JSON / key=value pairs whose key names a credential and the rest are masked by the expressions below.)
    private static readonly Regex[] SecretPatterns =
    {
        new(@"(?i)\bBearer(?:\s*[:=]\s*|\s+)[^\s,;""']+", RegexOptions.Compiled, Timeout),
        new(@"\bSG\.[\w\-]{8,}\.[\w\-]{8,}", RegexOptions.Compiled, Timeout),
    };
    private static readonly Regex ExpoToken = new(@"Expo(?:nent)?PushToken\[[^\]]*\]", RegexOptions.Compiled, Timeout);
    // key=value, key: value, "key":"value" and 'key'='value', with a quoted value that may hold spaces.
    // THE credential-name expression (shared with the v8 line through RedactionParityTests). A name that ENDS in one of the words:
    // api key, access key (also shared / secret access key), account key, private key, token, secret, password, passwd, pwd, with
    // any prefix (client_secret, refresh_token, clientSecret, Client-Secret, AccountKey, SharedAccessKey, private_key: a plain \b does
    // not fire after '_'). Plus sig / signature as whole names and <x>_sig / <x>-sig (a plain suffix match would hit "design"). Names
    // that merely START with a word (tokenizer, token_count, password_hash, secretary) are not credentials.
    private const string Keys = @"[\w-]*(?:api[_-]?key|access[_-]?key|account[_-]?key|private[_-]?key|token|secret|password|passwd|pwd)|sig|signature|[\w-]*[_-]sig";
    // A quoted value, with escaped quotes inside it; or an unterminated quote, which masks to the end of the line.
    private const string Quoted = @"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|[""'][^\r\n]*";
    // JSON context ("key": value, 'key'=value): an unquoted value is a literal, so it ends at a comma or white space, and the closing
    // brackets that follow it are kept; anything else inside it is part of the value.
    private static readonly Regex JsonKeyValue = new(
        @"(?i)(?<prefix>([""'])(" + Keys + @")\1\s*[=:]\s*)(?<value>" + Quoted + @"|[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
    // A JSON key written with \uXXXX escapes ("t\u006fken"): the key is decoded and tested against the same credential-name
    // expression, so an escape cannot hide a credential name. Only keys that contain an escape reach the evaluator.
    private static readonly Regex JsonEscapedKeyValue = new(
        @"(?i)(?<prefix>([""'])(?<key>[\w-]*(?:\\{1,2}u[0-9a-f]{4}[\w-]*)+)\1\s*[=:]\s*)(?<value>" + Quoted + @"|[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
    // The same, for JSON that was serialised into a string: the quotes around the key and the value are escaped (\"key\":\"value\"),
    // and a \uXXXX escape in the key is escaped again (\\u0070). The key is either one credential name (Keys) or a name that contains a
    // \uXXXX escape, which is decoded and tested like the one above. A plain key that is not a credential name does not match at all,
    // so it cannot consume the value, or a credential pair inside it or after it. The value is the escaped-quote string up to its
    // closing \", an unterminated one up to the end of the line, or an unquoted literal. Inside the value a backslash run is read as the
    // escaping of the inner JSON, so a secret holding a quote (\\\" : three backslashes and a quote) or ending in a backslash (\\\\ : four)
    // does not end the match early; any other shape that cannot be read leaves the value unterminated, which masks to the end of the
    // line (fail closed for a credential key). The value of a \u-escaped key that decodes to another name is scanned again, so a
    // credential pair nested in it is still masked. The alternatives cannot overlap, so the scan is linear.
    private static readonly Regex EscapedQuoteKeyValue = new(
        @"(?i)(?<prefix>\\""(?<key>(?:" + Keys + @")|[\w-]*(?:\\{1,2}u[0-9a-f]{4}[\w-]*)+)\\""\s*[=:]\s*)(?<value>\\""(?:[^\\\r\n]|\\\\\\""|\\\\\\\\|\\\\[^\\\r\n""]|\\[^\\\r\n""])*\\""|\\""[^\r\n]*|(?!\\)[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
    private static readonly Regex UnicodeEscape = new(@"\\{1,2}u([0-9a-fA-F]{4})", RegexOptions.Compiled, Timeout);
    private static readonly Regex CredentialName = new(@"(?i)^(?:" + Keys + @")$", RegexOptions.Compiled, Timeout);
    // key=value, key: value (form, query, log text): an unquoted value is everything up to the next white space, so a credential that
    // contains '}', ']', ')', '>' or '&' is masked whole (when in doubt, more is masked).
    private static readonly Regex PlainKeyValue = new(
        @"(?i)(?<prefix>(?<![\w-])(" + Keys + @")\s*[=:]\s*)(?<value>" + Quoted + @"|\S+)", RegexOptions.Compiled, Timeout);
    // "Authorization: Basic <token>": whatever token follows is masked, whether or not it looks like base64 (a header is a credential
    // by construction). The bare-word rule below is the one that needs the base64 look.
    private static readonly Regex AuthorizationBasic = new(@"(?i)\bAuthorization\s*[:=]\s*Basic\s+[^\s,;""']+", RegexOptions.Compiled, Timeout);
    // A bare "Basic <token>": a token that looks like base64 (a digit, '=', '+', '/' or an upper-case letter after the first
    // character) is masked, so the word "Basic" followed by an ordinary word is left alone.
    private static readonly Regex BasicAuth = new(@"(?i)\bBasic\s+[A-Za-z0-9+/]{8,}=*", RegexOptions.Compiled, Timeout);
    private static readonly Regex Base64Looking = new(@"[0-9=+/]|(?<=.)[A-Z]", RegexOptions.Compiled, Timeout);
    private static readonly Regex Email = new(@"[^\s@<>""',;]+@[^\s@<>""',;]+", RegexOptions.Compiled, Timeout);
    // Privacy first: any run of four or more digits (with any separators between them) is replaced. A small allowlist
    // keeps only "HTTP/1.1 503" and short dotted versions such as 8.0.400. A "code" rule is deliberately absent: "Your verification code: 482913" must not survive; provider error codes travel in ErrorCode. Each repetition
    // consumes a digit, so the match is linear.
    private static readonly Regex Number = new(
        @"(?<keep>HTTP/\d\.\d\s\d{3}|\b\d{1,2}\.\d{1,2}\.\d{1,4}(?:\.\d{1,4})?\b)|(?<num>\+?\d(?:[\s\-().]*\d){3,})",
        RegexOptions.Compiled, Timeout);

    private static string MaskEscapedKeyValue(Match m)
    {
        var key = UnicodeEscape.Replace(m.Groups["key"].Value, e => ((char)Convert.ToInt32(e.Groups[1].Value, 16)).ToString());
        return CredentialName.IsMatch(key)
            ? MaskValue(m)
            : m.Groups["prefix"].Value + EscapedQuoteKeyValue.Replace(m.Groups["value"].Value, MaskEscapedKeyValue);
    }

    private static string MaskValue(Match m) => m.Groups["prefix"].Value + (m.Groups["value"].Value[0] switch
    {
        '"' => "\"[secret]\"",
        '\'' => "'[secret]'",
        '\\' => "\\\"[secret]\\\"",
        _ => "[secret]",
    });

    /// <summary>Replaces e-mail addresses and digit runs of four or more digits (phone numbers, OTPs, ids) and truncates the text.</summary>
    /// <param name="text">The text to clean; may be null.</param>
    /// <returns>The cleaned text, or an empty string when <paramref name="text"/> is null.</returns>
    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        try
        {
            // The input is capped before matching so a hostile or huge text cannot cost more than a bounded scan.
            var capped = text.Length > MaxInput ? text.Substring(0, MaxInput) : text;
            var masked = ExpoToken.Replace(capped, "ExponentPushToken[redacted]");
            masked = SecretPatterns[0].Replace(masked, "Bearer [secret]");
            masked = SecretPatterns[1].Replace(masked, "[secret]");
            masked = AuthorizationBasic.Replace(masked, "Authorization: Basic [secret]");
            masked = BasicAuth.Replace(masked, m => Base64Looking.IsMatch(m.Value.Substring(m.Value.LastIndexOfAny(new[] { ' ', '\t' }) + 1)) ? "Basic [secret]" : m.Value);
            // Only the value is replaced, so JSON keeps its shape ("password":"[secret]") and key=value keeps its separator.
            masked = JsonKeyValue.Replace(masked, MaskValue);
            masked = JsonEscapedKeyValue.Replace(masked, MaskEscapedKeyValue);
            masked = EscapedQuoteKeyValue.Replace(masked, MaskEscapedKeyValue);
            masked = PlainKeyValue.Replace(masked, MaskValue);
            var clean = Number.Replace(Email.Replace(masked, "[email]"), m => m.Groups["keep"].Success ? m.Value : "[number]");
            return clean.Length <= MaxLength ? clean : clean.Substring(0, MaxLength) + "...";
        }
        catch (RegexMatchTimeoutException)
        {
            return "[redacted]";
        }
    }
}
