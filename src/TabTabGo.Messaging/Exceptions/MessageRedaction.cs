using System.Text;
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
        // The second alternative is a key cut by the input cap: SG. and any 1+ key characters up to the end of the input (anchored there, so
        // ordinary dotted names inside the text, SG.Models.Foo followed by a space or punctuation, are left alone).
        new(@"\bSG\.[\w\-]{8,}\.[\w\-]{8,}|\bSG\.[\w.\-]+\z", RegexOptions.Compiled, Timeout),
    };
    // The closing bracket is optional at the very end of the input: the input cap can cut the token in half.
    private static readonly Regex ExpoToken = new(@"Expo(?:nent)?PushToken\[[^\]]*(?:\]|\z)", RegexOptions.Compiled, Timeout);
    // key=value, key: value, "key":"value" and 'key'='value', with a quoted value that may hold spaces.
    // THE credential-name expression (shared with the v8 line through RedactionParityTests). A name that ENDS in one of the words:
    // api key, access key (also shared / secret access key), account key, private key, secret / shared / signing / auth / encryption key
    // (client secret key too), token, secret, password, passwd, pwd, with any prefix (client_secret, refresh_token, clientSecret,
    // Client-Secret, AccountKey, SharedAccessKey, private_key: a plain \b does not fire after '_'). Plus sig / signature / pass / key as
    // whole names and <x>_sig / <x>-sig (a plain suffix match would hit "design", "monkey", "bypass"). Names that merely START with a
    // word (tokenizer, token_count, password_hash, secretary) are not credentials. Also any name ending in _key / -key (master_key,
    // subscription_key, Ocp-Apim-Subscription-Key, x-functions-key), a camelCase name ending in Key (SubscriptionKey; the case-sensitive group
    // keeps monkey and turkey), the concatenated lower-case spellings (subscriptionkey, ocpapimsubscriptionkey, masterkey, primarykey, secondarykey,
    // serverkey, xfunctionskey; apikey, accesskey, secretkey and the rest of the list above already take an optional separator), and _signature / -signature with an optional number (X-Amz-Signature, oauth_signature, X-Hub-Signature-256).
    private const string Keys = @"[\w-]*(?:api[_-]?key|access[_-]?key|account[_-]?key|private[_-]?key|secret[_-]?key|shared[_-]?key|signing[_-]?key|auth[_-]?key|encryption[_-]?key|token|secret|password|passwd|pwd|subscriptionkey|masterkey|primarykey|secondarykey|serverkey|functionskey|[_-]key|[_-]signature(?:[_-]\d+)?)|(?-i:[\w-]*[a-z]Key)|sig|signature|pass|key|[\w-]*[_-]sig";
    // A quoted value, with escaped quotes inside it; or an unterminated quote, which masks to the end of the line.
    private const string Quoted = @"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|[""'][^\r\n]*";
    // JSON context ("key": value, 'key'=value): an unquoted value is a literal, so it ends at a comma or white space, and the closing
    // brackets that follow it are kept; anything else inside it is part of the value.
    private static readonly Regex JsonKeyValue = new(
        @"(?i)(?<prefix>([""'])(" + Keys + @")\1\s*[=:]\s*)(?<value>" + Quoted + @"|[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
    // A JSON key written with \uXXXX escapes ("t\u006fken"): the key is decoded and tested against the same credential-name
    // expression, so an escape cannot hide a credential name. The expression matches the key and its separator only; the value is read
    // (ValueAtQuoted) only when the decoded key is a credential name, so a key that decodes to another name consumes nothing and the
    // scan goes on inside its value, where a nested credential pair is found like any other.
    private static readonly Regex JsonEscapedKey = new(
        @"(?i)(?<prefix>([""'])(?<key>[\w-]*(?:\\{1,2}u[0-9a-f]{4}[\w-]*)+)\1\s*[=:]\s*)", RegexOptions.Compiled, Timeout);
    private static readonly Regex ValueAtQuoted = new(
        @"\G(?<value>" + Quoted + @"|[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
    // The same, for JSON that was serialised into a string: the quotes around the key and the value are escaped (\"key\":\"value\"),
    // and a \uXXXX escape in the key is escaped again (\\u0070). The key is either one credential name (Keys) or a name that contains a
    // \uXXXX escape, which is decoded and tested like the one above. Only the key and separator are matched here; MaskKeyedValues reads
    // the value, only for a credential key. A key that is not a credential name consumes nothing, so it cannot hide a credential pair
    // inside its value or after it. The value is the escaped-quote string up to its closing \", an unterminated one up to the end of the
    // line, or an unquoted literal. Inside the value a backslash run is read as the escaping of the inner JSON, so a secret holding a
    // quote (\\\" : three backslashes and a quote) or ending in a backslash (\\\\ : four) does not end the match early; any other shape
    // that cannot be read leaves the value unterminated, which masks to the end of the line (fail closed for a credential key).
    // Each key is matched once and the scan moves past it, so the scan is linear in the number of keys (no rescan per depth).
    private static readonly Regex EscapedQuoteKey = new(
        @"(?i)(?<prefix>\\""(?<key>(?:" + Keys + @")|[\w-]*(?:\\{1,2}u[0-9a-f]{4}[\w-]*)+)\\""\s*[=:]\s*)", RegexOptions.Compiled, Timeout);
    private static readonly Regex ValueAtEscapedQuote = new(
        @"\G(?<value>\\""(?:[^\\\r\n]|\\\\\\""|\\\\\\\\|\\\\[^\\\r\n""]|\\[^\\\r\n""])*\\""|\\""[^\r\n]*|(?!\\)[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
    private static readonly Regex UnicodeEscape = new(@"\\{1,2}u([0-9a-fA-F]{4})", RegexOptions.Compiled, Timeout);
    private static readonly Regex CredentialName = new(@"(?i)^(?:" + Keys + @")$", RegexOptions.Compiled, Timeout);
    // key=value, key: value (form, query, log text): an unquoted value is everything up to the next white space, so a credential that
    // contains '}', ']', ')', '>' or '&' is masked whole (when in doubt, more is masked).
    private static readonly Regex PlainKeyValue = new(
        @"(?i)(?<prefix>(?<![\w-])(" + Keys + @")\s*(?:[=:]|%3[AD])\s*)(?<value>" + Quoted + @"|\S+)", RegexOptions.Compiled, Timeout);
    // "Authorization: Basic <token>": whatever token follows is masked, whether or not it looks like base64 (a header is a credential
    // by construction). The bare-word rule below is the one that needs the base64 look.
    private static readonly Regex AuthorizationBasic = new(@"(?i)\bAuthorization\s*[:=]\s*Basic\s+[^\s,;""']+", RegexOptions.Compiled, Timeout);
    // "Authorization: <scheme> <credentials>": a scheme whose credentials are a list (Digest, AWS4-HMAC-SHA256, OAuth, Hawk) is masked to the
    // end of the line; a single-token scheme (Token, Negotiate, NTLM, ApiKey, App, SSWS, Key, Bot, JWT, GenieKey, X-Api-Key, ...) masks its token.
    // Any other value is an unknown scheme or prose: the first token is masked, and so is the token right after it (same line) unless that
    // token is, whole, one of a short list of common English words (required, header, missing, invalid, ...): then the line is prose
    // ("Authorization: required header missing; request id ...") and only the first token is masked. Fail closed on doubt: any other second
    // token (a digit, an opaque string, a word not in the list, a word with punctuation) is masked with the first. Nothing beyond the second
    // token is looked at. The scheme word of a known scheme stays. A Basic / Bearer
    // value that the rules above already masked is left as it is.
    private static readonly Regex AuthorizationAny = new(
        @"(?i)(?<prefix>\bAuthorization\s*[:=](?>\s*))(?!(?:Basic|Bearer)\s\[secret\])(?:(?<keep>(?:Digest|AWS4-HMAC-SHA256|OAuth|Hawk|SharedKeyLite|SharedKey|MAC)[ \t]+)(?<value>[^\r\n]+)"
        + @"|(?<keep>(?:Token|Negotiate|NTLM|ApiKey|Splunk|App|SSWS|Key|Klaviyo-API-Key|Bot|Bearer-Token|JWT|GenieKey|X-Api-Key|AWS|GoogleLogin)[ \t]+)(?<value>\S+)"
        + @"|(?<value>\S+(?:[ \t]+(?!(?:required|header|missing|invalid|expired|denied|failed|not|is|was|scheme|token|credentials|provided|unsupported|malformed|unauthorized|forbidden|rejected|unknown|bad|wrong|no|none|null|empty|supplied|expected|needed|must|should|please|see|for|with|the|a|an|and|or|request)(?!\S))\S+)?))",
        RegexOptions.Compiled, Timeout);
    // XML / SOAP element form: <Password>x</Password>, <ApiKey attr="1">x</ApiKey>, any letter case, white space (also new lines) around
    // the value, an entity-encoded value (&#x68;unter2: the text up to the next tag is masked whole). A CDATA section is masked with its
    // wrapper, to the closing ]]> (the first one: a "]]" inside the data does not end it) or, when it is never closed, to the end of the
    // input. The lazy scan visits each character once, so it is linear, and a match consumes what it scanned.
    private static readonly Regex XmlElement = new(
        @"(?i)(?<prefix><(?:[\w.-]+:)?(?:" + Keys + @")(?:\s[^<>]*)?>\s*)(?<value><!\[CDATA\[[\s\S]*?(?:\]\]>|\z)|[^<\s][^<]*)", RegexOptions.Compiled, Timeout);
    // Attribute-style pairs: <add key="ApiKey" value="x"/>, <param name="password" value="x"/>. When a key / name attribute of a tag holds
    // a credential name, the value attribute of the same tag is masked, in either order. The tag is read by a small scanner that follows the
    // quoting (a '>' inside "..." or '...' does not end the tag; an unquoted value ends at white space or '>'), once from left to right, so it is
    // linear: it resumes after the end it found. Fail closed: an attribute whose quote is never closed is masked to the end of the line.
    private static readonly Regex XmlTagStart = new(@"<[\w:.-]+(?=\s)", RegexOptions.Compiled, Timeout);

    private readonly struct XmlAttr
    {
        public XmlAttr(string name, int valueStart, int valueLength, bool unterminated)
        {
            Name = name;
            ValueStart = valueStart;
            ValueLength = valueLength;
            Unterminated = unterminated;
        }

        public string Name { get; }

        public int ValueStart { get; }

        public int ValueLength { get; }

        public bool Unterminated { get; }
    }

    private static int EndOfLine(string text, int from)
    {
        var end = text.IndexOfAny(new[] { '\r', '\n' }, from);
        return end < 0 ? text.Length : end;
    }

    // Reads the attributes of one tag from `i` (just after the tag name) and returns the position after the tag: after '>', at a '<' that
    // starts the next tag, or at the end of the text / line when a quote is never closed.
    private static int ScanTag(string text, int i, List<XmlAttr> attributes)
    {
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c) || c == '/')
            {
                i++;
                continue;
            }

            if (c == '>')
            {
                return i + 1;
            }

            if (c == '<')
            {
                return i;
            }

            if (c == '"' || c == '\'')
            {
                // A stray quoted run: skipped as a whole, so a '>' inside it does not end the tag.
                var strayClose = text.IndexOf(c, i + 1);
                if (strayClose < 0)
                {
                    var eol = EndOfLine(text, i + 1);
                    attributes.Add(new XmlAttr(string.Empty, i + 1, eol - (i + 1), true));
                    return eol;
                }

                i = strayClose + 1;
                continue;
            }

            var nameStart = i;
            while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_' || text[i] == ':' || text[i] == '.' || text[i] == '-'))
            {
                i++;
            }

            if (i == nameStart)
            {
                i++;
                continue;
            }

            var name = text.Substring(nameStart, i - nameStart);
            var j = i;
            while (j < text.Length && char.IsWhiteSpace(text[j]))
            {
                j++;
            }

            if (j >= text.Length || text[j] != '=')
            {
                continue;
            }

            j++;
            while (j < text.Length && char.IsWhiteSpace(text[j]))
            {
                j++;
            }

            if (j >= text.Length)
            {
                return j;
            }

            var quote = text[j];
            if (quote == '"' || quote == '\'')
            {
                var close = text.IndexOf(quote, j + 1);
                if (close < 0)
                {
                    var eol = EndOfLine(text, j + 1);
                    attributes.Add(new XmlAttr(name, j + 1, eol - (j + 1), true));
                    return eol;
                }

                attributes.Add(new XmlAttr(name, j + 1, close - j - 1, false));
                i = close + 1;
                continue;
            }

            var k = j;
            while (k < text.Length && !char.IsWhiteSpace(text[k]) && text[k] != '>' && text[k] != '<')
            {
                k++;
            }

            // value=abc/> : the '/' belongs to the tag, not to the value.
            if (k - j > 1 && text[k - 1] == '/' && k < text.Length && text[k] == '>')
            {
                k--;
            }

            attributes.Add(new XmlAttr(name, j, k - j, false));
            i = k;
        }

        return text.Length;
    }

    private static bool HoldsCredentialName(string text, List<XmlAttr> attributes)
    {
        foreach (var attribute in attributes)
        {
            if (attribute.ValueLength <= 0 || (!attribute.Name.Equals("key", StringComparison.OrdinalIgnoreCase) && !attribute.Name.Equals("name", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            // AppSettings:ApiKey, Settings.Password: the last segment names the setting.
            var setting = text.Substring(attribute.ValueStart, attribute.ValueLength);
            if (CredentialName.IsMatch(setting.Substring(setting.LastIndexOfAny(new[] { ':', '.', '/' }) + 1)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSettingTag(string tagStart) =>
        tagStart.Equals("<setting", StringComparison.OrdinalIgnoreCase) || tagStart.Equals("<add", StringComparison.OrdinalIgnoreCase)
        || tagStart.Equals("<param", StringComparison.OrdinalIgnoreCase) || tagStart.Equals("<property", StringComparison.OrdinalIgnoreCase);

    // The text content of a <value> element that starts at `from` (white space allowed before it): a CDATA section to its closing ]]> (or the
    // end of the input), plain text up to the next '<'. childEnd == childStart when there is no such element.
    private static int ValueChildContent(string text, int from, out int childEnd)
    {
        childEnd = from;
        var v = from;
        while (v < text.Length && char.IsWhiteSpace(text[v]))
        {
            v++;
        }

        if (string.Compare(text, v, "<value", 0, 6, StringComparison.OrdinalIgnoreCase) != 0 || v + 6 >= text.Length
            || (text[v + 6] != '>' && !char.IsWhiteSpace(text[v + 6])))
        {
            return from;
        }

        var close = text.IndexOf('>', v + 6);
        if (close < 0)
        {
            return from;
        }

        var contentStart = close + 1;
        if (string.Compare(text, contentStart, "<![CDATA[", 0, 9, StringComparison.OrdinalIgnoreCase) == 0)
        {
            var end = text.IndexOf("]]>", contentStart, StringComparison.Ordinal);
            childEnd = end < 0 ? text.Length : end + 3;
        }
        else
        {
            var end = text.IndexOf('<', contentStart);
            childEnd = end < 0 ? text.Length : end;
        }

        return contentStart;
    }

    private static string MaskAttributePairs(string input)
    {
        var result = new StringBuilder();
        var masked = false;
        var copied = 0;
        var position = 0;
        var attributes = new List<XmlAttr>();
        var pending = new List<(int Start, int Length)>();
        while (position < input.Length)
        {
            var start = XmlTagStart.Match(input, position);
            if (!start.Success)
            {
                break;
            }

            attributes.Clear();
            pending.Clear();
            position = ScanTag(input, start.Index + start.Length, attributes);
            if (!HoldsCredentialName(input, attributes))
            {
                continue;
            }

            foreach (var attribute in attributes)
            {
                // The value attribute, and any attribute whose quote was never closed (the value could not be located: mask to the end of the line).
                if (attribute.ValueLength > 0 && (attribute.Unterminated || attribute.Name.Equals("value", StringComparison.OrdinalIgnoreCase)))
                {
                    pending.Add((attribute.ValueStart, attribute.ValueLength));
                }
            }

            // .NET user.config: <setting name="client_secret"><value>x</value></setting>: the content of the <value> child that follows is masked.
            if (IsSettingTag(start.Value) && position >= 2 && input[position - 2] != '/')
            {
                var childStart = ValueChildContent(input, position, out var childEnd);
                if (childEnd > childStart)
                {
                    pending.Add((childStart, childEnd - childStart));
                    position = childEnd;
                }
            }

            foreach (var (maskStart, maskLength) in pending)
            {
                masked = true;
                result.Append(input, copied, maskStart - copied).Append("[secret]");
                copied = maskStart + maskLength;
            }
        }

        return masked ? result.Append(input, copied, input.Length - copied).ToString() : input;
    }

    // Azure Storage: The MAC signature found in the HTTP request '<sig>' is not the same as any computed signature.
    private static readonly Regex MacSignature = new(
        @"(?i)(?<prefix>MAC\s+signature\s+found\s+in\s+the\s+HTTP\s+request\s+['""]?)(?<value>[^'""\s]+)", RegexOptions.Compiled, Timeout);
    // A bare "Basic <token>": a token that looks like base64 (a digit, '=', '+', '/' or an upper-case letter after the first
    // character) is masked, so the word "Basic" followed by an ordinary word is left alone.
    private static readonly Regex BasicAuth = new(@"(?i)\bBasic\s+[A-Za-z0-9+/]{8,}=*", RegexOptions.Compiled, Timeout);
    private static readonly Regex Base64Looking = new(@"[0-9=+/]|(?<=.)[A-Z]", RegexOptions.Compiled, Timeout);
    // Also the URL-encoded form (john.doe%40example.com, mailto%3Ajohn%40example.com): %40 is an '@'.
    private static readonly Regex Email = new(@"[^\s@<>""',;]+(?:@|%40)[^\s@<>""',;]+", RegexOptions.Compiled, Timeout);
    // A dotted quad is an IPv4 address (10.0.5.12, 52.14.7.8): masked whatever its digit count, before the version allowlist below.
    private static readonly Regex IPv4 = new(@"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?!\.?\d)", RegexOptions.Compiled, Timeout);
    // Privacy first: any run of four or more digits (with any separators between them) is replaced. A small allowlist
    // keeps only "HTTP/1.1 503" and a three-group dotted version such as 8.0.400 that is not followed by another group or digit (a
    // four- or five-group dotted number is a phone number or an address, and is masked). '/' separates digits too (12/34/56/78). A "code" rule is deliberately absent: "Your verification code: 482913" must not survive; provider error codes travel in ErrorCode. Each repetition
    // consumes a digit, so the match is linear.
    private static readonly Regex Number = new(
        @"(?<keep>HTTP/\d\.\d\s\d{3}|\b\d{1,2}\.\d{1,2}\.\d{1,4}\b(?![.\-]?\d))|(?<num>\+?\d(?:[\s\-()./]*\d){3,})",
        RegexOptions.Compiled, Timeout);

    // Walks the key matches left to right. A credential key (after decoding \uXXXX escapes) has its value read and masked, and the scan
    // resumes after the value; any other key is passed over (only its prefix is skipped), so what follows it is scanned too.
    private static string MaskKeyedValues(string input, Regex keyPrefix, Regex valueAt)
    {
        var result = new StringBuilder();
        var masked = false;
        var copied = 0;
        var position = 0;
        while (position < input.Length)
        {
            var key = keyPrefix.Match(input, position);
            if (!key.Success)
            {
                break;
            }

            var valueStart = key.Index + key.Length;
            position = valueStart;
            if (!CredentialName.IsMatch(DecodeEscapes(key.Groups["key"].Value)))
            {
                continue;
            }

            var value = valueAt.Match(input, valueStart);
            if (!value.Success)
            {
                continue;
            }

            masked = true;
            result.Append(input, copied, valueStart - copied).Append(MaskedValue(value.Groups["value"].Value));
            copied = position = value.Index + value.Length;
        }

        return masked ? result.Append(input, copied, input.Length - copied).ToString() : input;
    }

    private static string DecodeEscapes(string key) =>
        UnicodeEscape.Replace(key, e => ((char)Convert.ToInt32(e.Groups[1].Value, 16)).ToString());

    private static string MaskValue(Match m) => m.Groups["prefix"].Value + MaskedValue(m.Groups["value"].Value);

    private static string MaskedValue(string value) => value[0] switch
    {
        '"' => "\"[secret]\"",
        '\'' => "'[secret]'",
        '\\' => "\\\"[secret]\\\"",
        _ => "[secret]",
    };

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
            masked = AuthorizationAny.Replace(masked, m => m.Groups["prefix"].Value + m.Groups["keep"].Value + "[secret]");
            masked = MacSignature.Replace(masked, m => m.Groups["prefix"].Value + "[secret]");
            masked = XmlElement.Replace(masked, m => m.Groups["prefix"].Value + "[secret]");
            masked = MaskAttributePairs(masked);
            masked = BasicAuth.Replace(masked, m => Base64Looking.IsMatch(m.Value.Substring(m.Value.LastIndexOfAny(new[] { ' ', '\t' }) + 1)) ? "Basic [secret]" : m.Value);
            // Only the value is replaced, so JSON keeps its shape ("password":"[secret]") and key=value keeps its separator.
            masked = JsonKeyValue.Replace(masked, MaskValue);
            masked = MaskKeyedValues(masked, JsonEscapedKey, ValueAtQuoted);
            masked = MaskKeyedValues(masked, EscapedQuoteKey, ValueAtEscapedQuote);
            masked = PlainKeyValue.Replace(masked, MaskValue);
            var clean = Number.Replace(IPv4.Replace(Email.Replace(masked, "[email]"), "[ip]"), m => m.Groups["keep"].Success ? m.Value : "[number]");
            return clean.Length <= MaxLength ? clean : clean.Substring(0, MaxLength) + "...";
        }
        catch (RegexMatchTimeoutException)
        {
            return "[redacted]";
        }
    }
}
