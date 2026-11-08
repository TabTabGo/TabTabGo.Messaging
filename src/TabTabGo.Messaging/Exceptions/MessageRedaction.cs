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
    private static readonly Regex KeyValueSecret = new(
        @"(?i)\b(api[_-]?key|access[_-]?token|auth[_-]?token|token|password|passwd|pwd|secret)\s*[=:]\s*[^\s&;,""'\]]+", RegexOptions.Compiled, Timeout);
    private static readonly Regex Email = new(@"[^\s@<>""',;]+@[^\s@<>""',;]+", RegexOptions.Compiled, Timeout);
    // Privacy first: any run of four or more digits (with any separators between them) is replaced. A small allowlist
    // keeps only "HTTP/1.1 503" and short dotted versions such as 8.0.400. A "code" rule is deliberately absent: "Your verification code: 482913" must not survive; provider error codes travel in ErrorCode. Each repetition
    // consumes a digit, so the match is linear.
    private static readonly Regex Number = new(
        @"(?<keep>HTTP/\d\.\d\s\d{3}|\b\d{1,2}\.\d{1,2}\.\d{1,4}(?:\.\d{1,4})?\b)|(?<num>\+?\d(?:[\s\-().]*\d){3,})",
        RegexOptions.Compiled, Timeout);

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
            masked = KeyValueSecret.Replace(masked, m => m.Groups[1].Value + "=[secret]");
            var clean = Number.Replace(Email.Replace(masked, "[email]"), m => m.Groups["keep"].Success ? m.Value : "[number]");
            return clean.Length <= MaxLength ? clean : clean.Substring(0, MaxLength) + "...";
        }
        catch (RegexMatchTimeoutException)
        {
            return "[redacted]";
        }
    }
}
