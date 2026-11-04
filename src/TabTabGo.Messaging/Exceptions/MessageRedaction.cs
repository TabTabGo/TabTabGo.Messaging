using System.Text.RegularExpressions;

namespace TabTabGo.Messaging.Exceptions;

/// <summary>
/// Removes recipient identifiers from free text (provider error text, status lines) before it is kept on an
/// exception or written to a log (ADR 0005 section 6). Message bodies cannot be recognised in free text, so the
/// result is also cut to <see cref="MaxLength"/> characters.
/// </summary>
internal static class MessageRedaction
{
    /// <summary>The longest text kept after redaction.</summary>
    public const int MaxLength = 200;

    private static readonly Regex Email = new(@"[^\s@<>""',;]+@[^\s@<>""',;]+", RegexOptions.Compiled);
    private static readonly Regex Number = new(@"\+?\d[\d\s\-().]{5,}\d", RegexOptions.Compiled);

    /// <summary>Replaces e-mail addresses and phone-number-like digit runs and truncates the text.</summary>
    /// <param name="text">The text to clean; may be null.</param>
    /// <returns>The cleaned text, or an empty string when <paramref name="text"/> is null.</returns>
    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var clean = Number.Replace(Email.Replace(text, "[email]"), "[number]");
        return clean.Length <= MaxLength ? clean : clean.Substring(0, MaxLength) + "...";
    }
}
