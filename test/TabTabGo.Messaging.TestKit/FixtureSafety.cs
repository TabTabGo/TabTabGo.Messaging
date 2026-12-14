using System.Text.RegularExpressions;

namespace TabTabGo.Messaging.TestKit;

/// <summary>Finds key-shaped strings in the recorded fixtures so a real secret can never be committed in one.</summary>
public static class FixtureSafety
{
    private static readonly Regex[] Patterns =
    {
        new(@"SG\.[A-Za-z0-9_\-]{16,}\.[A-Za-z0-9_\-]{16,}", RegexOptions.Compiled),   // SendGrid API key
        new(@"\bAC[0-9a-fA-F]{32}\b", RegexOptions.Compiled),                           // Twilio account SID
        new(@"\b[0-9a-f]{32}\b", RegexOptions.Compiled),                                // 32-hex auth token
        new(@"ExponentPushToken\[[^\]]{10,}\]", RegexOptions.Compiled),                 // a real-looking Expo token
        new(@"[A-Za-z0-9+/]{40,}={0,2}", RegexOptions.Compiled),                        // long base64 secret
        new(@"-----BEGIN [A-Z ]*PRIVATE KEY-----", RegexOptions.Compiled),
    };

    /// <summary>Returns "file: match" for every key-shaped string found under <paramref name="fixturesRoot"/>.</summary>
    public static IReadOnlyList<string> FindKeyShapedStrings(string fixturesRoot)
    {
        var hits = new List<string>();
        foreach (var file in Directory.EnumerateFiles(fixturesRoot, "*.json", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            hits.AddRange(Patterns.SelectMany(p => p.Matches(text).Select(m => $"{Path.GetFileName(file)}: {m.Value[..Math.Min(8, m.Value.Length)]}...")));
        }

        return hits;
    }
}
