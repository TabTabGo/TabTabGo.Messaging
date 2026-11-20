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
    // Secrets are masked before anything else: bearer tokens, SendGrid keys, Expo push tokens and key=value / key: value
    // pairs whose key names a credential (api key, token, password, secret).
    private static readonly Regex[] SecretPatterns =
    {
        new(@"(?i)\bBearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.Compiled, Timeout),
        new(@"\bSG\.[\w\-]{8,}\.[\w\-]{8,}", RegexOptions.Compiled, Timeout),
    };
    private static readonly Regex ExpoToken = new(@"Expo(?:nent)?PushToken\[[^\]]*\]", RegexOptions.Compiled, Timeout);
    // Credential names. A key is a whole identifier (letters, digits, '_' and '-') that ENDS in one of these words, so
    // compound names (client_secret, clientSecret, Client-Secret, refresh_token, db_password, x-api-key, AccountKey,
    // SharedAccessKey) are covered, while "tokenizer" and "design" are not. "sig" (shared-access signatures) counts only
    // as a whole segment: "sig" or "<something>-sig" / "<something>_sig".
    private const string Names = @"api[_-]?key|access[_-]?key|account[_-]?key|shared[_-]?access[_-]?key|secret[_-]?access[_-]?key|private[_-]?key|token|secret|password|passwd|pwd";
    private const string Key = @"(?:[\w\-]*?(?:" + Names + @")|(?:[\w\-]*[_\-])?sig)";
    // A quoted value, with escaped quotes inside it; an unterminated quote cannot be bounded, so it masks to the end of the line.
    private const string Quoted = @"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|""[^\r\n]*|'[^\r\n]*";
    // JSON context ("key": value, 'key'=value): an unquoted value is a literal, so it ends at a comma or white space, and the closing
    // brackets that follow it are kept; anything else inside it is part of the value.
    private static readonly Regex JsonKeyValue = new(
        @"(?i)(?<prefix>(?<q>[""'])" + Key + @"\k<q>\s*[=:]\s*)(?<value>" + Quoted + @"|[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
    // key=value, key: value (form, query, log text): an unquoted value is everything up to the next white space, so a credential that
    // contains '}', ']', ')', '>' or '&' is masked whole (when in doubt, more is masked).
    private static readonly Regex PlainKeyValue = new(
        @"(?i)(?<prefix>(?<![\w\-])" + Key + @"\s*[=:]\s*)(?<value>" + Quoted + @"|\S+)", RegexOptions.Compiled, Timeout);
    // Authorization: Basic <anything up to a separator>: masked whatever the token looks like.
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

    // Only the value is replaced, so JSON keeps its shape ("password":"[secret]") and key=value keeps its separator.
    private static string MaskValue(Match m) => m.Groups["prefix"].Value + (m.Groups["value"].Value[0] switch
    {
        '"' => "\"[secret]\"",
        '\'' => "'[secret]'",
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
            masked = JsonKeyValue.Replace(masked, MaskValue);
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
