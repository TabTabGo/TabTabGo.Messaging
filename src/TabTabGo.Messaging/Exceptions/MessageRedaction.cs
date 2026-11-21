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
    private const string Keys = @"[\w-]*(?:api[_-]?key|access[_-]?key|account[_-]?key|private[_-]?key|secret[_-]?key|shared[_-]?key|signing[_-]?key|auth[_-]?key|encryption[_-]?key|token|secret|password|passwd|pwd|passphrase|pass[_-]?phrase|passcode|subscriptionkey|masterkey|primarykey|secondarykey|serverkey|functionskey|[_-]key|[_-]signature(?:[_-]\d+)?)|(?-i:[\w-]*[a-z]Key)|sig|signature|pass|key|[\w-]*[_-]sig";
    // The same names with a dotted or colon-separated prefix (spring.mail.password, Smtp:Password, a.b.secret_key), for the quoted-key and XML forms where
    // the key is delimited by quotes or angle brackets.
    private static readonly string KeysDotted = Keys.Replace(@"[\w-]*", @"[\w.:-]*");
    // A quoted value, with escaped quotes inside it; or an unterminated quote, which masks to the end of the line.
    private const string Quoted = @"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|[""'][^\r\n]*";
    // JSON context ("key": value, 'key'=value): an unquoted value is a literal, so it ends at a comma or white space, and the closing
    // brackets that follow it are kept; anything else inside it is part of the value.
    private static readonly Regex JsonKeyValue = new(
        @"(?i)(?<prefix>([""'])(" + KeysDotted + @")\1\s*[=:]\s*)(?<value>" + Quoted + @"|[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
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
    // that cannot be read leaves the value unterminated, which masks to the end of the line when no later quote is on it; a later quote (usually the next
    // key's opening quote) ends the value there, so the pair after a malformed credential value can leak (documented residual).
    // Each key is matched once and the scan moves past it, so the scan is linear in the number of keys (no rescan per depth).
    private static readonly Regex EscapedQuoteKey = new(
        @"(?i)(?<prefix>\\""(?<key>(?:" + KeysDotted + @")|[\w-]*(?:\\{1,2}u[0-9a-f]{4}[\w-]*)+)\\""\s*[=:]\s*)", RegexOptions.Compiled, Timeout);
    private static readonly Regex ValueAtEscapedQuote = new(
        @"\G(?<value>\\""(?:[^\\\r\n]|\\\\\\""|\\\\\\\\|\\\\[^\\\r\n""]|\\[^\\\r\n""])*\\""|\\""[^\r\n]*|(?!\\)[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled, Timeout);
    private static readonly Regex UnicodeEscape = new(@"\\{1,2}u([0-9a-fA-F]{4})", RegexOptions.Compiled, Timeout);
    private static readonly Regex CredentialName = new(@"(?i)^(?:" + KeysDotted + @")$", RegexOptions.Compiled, Timeout);
    // key=value, key: value (form, query, log text): the name may follow an encoded separator (...%26sig%3Dx: after %26 a plain \b would not fire). An unquoted value is everything up to the next white space, so a credential that
    // contains '}', ']', ')', '>' or '&' is masked whole (when in doubt, more is masked).
    private static readonly Regex PlainKeyValue = new(
        @"(?i)(?<prefix>(?:(?<![\w-])|(?<=%[0-9A-Fa-f]{2}))(" + Keys + @")\s*(?:[=:]|%3[AD])\s*)(?<value>" + Quoted + @"|\S+)", RegexOptions.Compiled, Timeout);
    // "Authorization: Basic <token>": whatever token follows is masked, whether or not it looks like base64 (a header is a credential
    // by construction). The bare-word rule below is the one that needs the base64 look.
    private static readonly Regex AuthorizationBasic = new(@"(?i)\bAuthorization\s*[:=]\s*Basic\s+[^\s,;""']+", RegexOptions.Compiled, Timeout);
    // "Authorization: <value>" (also a quoted JSON key, "Authorization":"Token x": then the value ends at a quote). The value is read token by token
    // (MaskAuthorization); a token that ends in a comma ends a challenge / credential of a list. A scheme whose credentials are a list (Digest,
    // AWS4-HMAC-SHA256, OAuth, Hawk, SharedKey) masks the rest of the value; a single-token scheme (Token, Api-Key, Key, Bot, JWT, GoogleLogin, AWS,
    // Basic, ..., with an optional colon after it) masks its token; any other first token is masked together with the one after it unless that one is,
    // whole, a common English word (required, header, missing, ...; nothing credential-like). Later tokens of a challenge are masked when they look
    // opaque (a digit but not only digits, an upper-case letter after the first character together with a lower-case one, or 20 or more
    // base64 / hex-ish characters). Plain prose stays ("Authorization: required header missing; request id abc-def failed ...").
    private static readonly Regex AuthorizationAny = new(
        @"(?i)(?<prefix>\bAuthorization[""']?\s*[:=](?>\s*)(?<q>[""'])?)(?<value>(?(q)[^""'\r\n]+|[^\r\n]+))", RegexOptions.Compiled, Timeout);

    private static readonly HashSet<string> SingleTokenSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Token", "Negotiate", "NTLM", "ApiKey", "Api-Key", "Splunk", "App", "SSWS", "Key", "Klaviyo-API-Key", "Bot", "Bearer-Token", "JWT", "GenieKey",
        "X-Api-Key", "AWS", "GoogleLogin", "Zoho-oauthtoken", "Bearer", "Basic",
    };

    private static readonly HashSet<string> ListSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Digest", "AWS4-HMAC-SHA256", "OAuth", "Hawk", "SharedKeyLite", "SharedKey", "MAC",
    };

    private static readonly HashSet<string> ProseWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "required", "header", "missing", "invalid", "expired", "denied", "failed", "not", "is", "was", "provided", "unsupported", "malformed",
        "unauthorized", "forbidden", "rejected", "unknown", "bad", "wrong", "no", "none", "null", "empty", "supplied", "expected", "needed", "must",
        "should", "please", "see", "for", "with", "the", "a", "an", "and", "or", "request",
    };

    private static bool LooksOpaque(string token)
    {
        var digits = false;
        var onlyDigits = true;
        var lower = false;
        var upperAfterFirst = false;
        var encodedLooking = true;
        for (var i = 0; i < token.Length; i++)
        {
            var c = token[i];
            if (char.IsDigit(c))
            {
                digits = true;
            }
            else
            {
                onlyDigits = false;
            }

            lower |= char.IsLower(c);
            upperAfterFirst |= i > 0 && char.IsUpper(c);
            encodedLooking &= char.IsLetterOrDigit(c) || c == '+' || c == '/' || c == '=' || c == '.' || c == '_' || c == '~' || c == '-';
        }

        // A token of only digits is left to the number rule ("error code 21211" appears as "[number]").
        return !onlyDigits && (digits || (lower && upperAfterFirst) || (token.Length >= 20 && encodedLooking));
    }

    private static string MaskAuthorization(Match m)
    {
        var value = m.Groups["value"].Value;
        var result = new StringBuilder(m.Groups["prefix"].Value);
        var segmentToken = 0; // index of the token inside the current challenge / credential
        var kind = 0; // 0 unknown scheme, 1 single-token scheme, 2 list scheme
        var previousMasked = false;
        var previousComma = false;
        var position = 0;
        while (position < value.Length)
        {
            var spaceStart = position;
            while (position < value.Length && (value[position] == ' ' || value[position] == '\t'))
            {
                position++;
            }

            var space = value.Substring(spaceStart, position - spaceStart);
            var tokenStart = position;
            while (position < value.Length && value[position] != ' ' && value[position] != '\t')
            {
                position++;
            }

            if (position == tokenStart)
            {
                result.Append(space);
                break;
            }

            var token = value.Substring(tokenStart, position - tokenStart);
            var comma = kind != 2 && token.EndsWith(",", StringComparison.Ordinal);
            var core = comma ? token.Substring(0, token.Length - 1) : token;
            bool mask;
            if (segmentToken == 0)
            {
                var scheme = core.TrimEnd(':');
                kind = SingleTokenSchemes.Contains(scheme) ? 1 : ListSchemes.Contains(scheme) ? 2 : 0;
                mask = kind == 0 && core != "[secret]";
            }
            else if (segmentToken == 1)
            {
                mask = kind != 0 || !ProseWords.Contains(core);
            }
            else
            {
                mask = kind == 2 || LooksOpaque(core);
            }

            // Text that earlier rules already masked ("Bearer [secret]") stays one "[secret]".
            mask |= core.StartsWith("[secret]", StringComparison.Ordinal);
            if (!mask)
            {
                result.Append(space).Append(token);
            }
            else if (!previousMasked || previousComma)
            {
                result.Append(space).Append("[secret]").Append(comma ? "," : string.Empty);
            }
            else if (comma)
            {
                result.Append(',');
            }

            previousMasked = mask;
            previousComma = comma;
            if (comma)
            {
                segmentToken = 0;
                kind = 0;
            }
            else
            {
                segmentToken++;
            }
        }

        return result.ToString();
    }

    // XML / SOAP element form: <Password>x</Password>, <ApiKey attr="1">x</ApiKey>, any letter case, white space (also new lines) around
    // the value, an entity-encoded value (&#x68;unter2: the text up to the next tag is masked whole). A CDATA section is masked with its
    // wrapper, to the closing ]]> (the first one: a "]]" inside the data does not end it) or, when it is never closed, to the end of the
    // input. The lazy scan visits each character once, so it is linear, and a match consumes what it scanned.
    private static readonly Regex XmlElement = new(
        @"(?i)(?<prefix><(?:" + KeysDotted + @")(?:\s[^<>]*)?(?<!/)>\s*)(?<value><!\[CDATA\[[\s\S]*?(?:\]\]>|\z)|[^<\s][^<]*)", RegexOptions.Compiled, Timeout);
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

    // The end of a quoted run that starts at `from`: the closing quote, or, when the quote is never closed, the end of the line or a '<' that
    // starts a new tag (a name character, '/', '!' or '?' after it). The run stops there and is unterminated, so an unclosed quote can never hide
    // the tag after it.
    private static int QuoteRunEnd(string text, int from, char quote, out bool closed)
    {
        var i = from;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == quote)
            {
                closed = true;
                return i;
            }

            if (c == '\r' || c == '\n')
            {
                break;
            }

            if (c == '<' && i + 1 < text.Length && (char.IsLetterOrDigit(text[i + 1]) || text[i + 1] == '_' || text[i + 1] == ':' || text[i + 1] == '.'
                || text[i + 1] == '-' || text[i + 1] == '/' || text[i + 1] == '!' || text[i + 1] == '?'))
            {
                break;
            }

            i++;
        }

        closed = false;
        return i;
    }

    // Reads the attributes of one tag from `i` (just after the tag name) and returns the position after the tag: after '>', at a '<' that
    // starts the next tag, or where an unterminated quoted run stopped (see QuoteRunEnd).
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
                // A stray quoted run: skipped as a whole, so a '>' inside it does not end the tag; unterminated, it ends where QuoteRunEnd stops.
                var strayEnd = QuoteRunEnd(text, i + 1, c, out var strayClosed);
                if (!strayClosed)
                {
                    attributes.Add(new XmlAttr(string.Empty, i + 1, strayEnd - (i + 1), true));
                    return strayEnd;
                }

                i = strayEnd + 1;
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
                var close = QuoteRunEnd(text, j + 1, quote, out var closed);
                if (!closed)
                {
                    attributes.Add(new XmlAttr(name, j + 1, close - (j + 1), true));
                    return close;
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

    private static bool IsSettingTag(string tagStart) =>
        tagStart.Equals("<setting", StringComparison.OrdinalIgnoreCase) || tagStart.Equals("<add", StringComparison.OrdinalIgnoreCase)
        || tagStart.Equals("<param", StringComparison.OrdinalIgnoreCase) || tagStart.Equals("<property", StringComparison.OrdinalIgnoreCase)
        || tagStart.Equals("<entry", StringComparison.OrdinalIgnoreCase);

    private static string LastSegment(string name) => name.Substring(name.LastIndexOfAny(new[] { ':', '.', '/' }) + 1);

    // The text content that follows a setting's start tag, from `from`: a <value> child (white space allowed before it: its content, a CDATA
    // section to its closing ]]> or the end of the input, or plain text up to the next '<'), or plain text up to the next '<'.
    // childEnd == childStart when there is nothing to mask.
    private static int SettingContent(string text, int from, out int childEnd)
    {
        childEnd = from;
        var v = from;
        while (v < text.Length && char.IsWhiteSpace(text[v]))
        {
            v++;
        }

        if (string.Compare(text, v, "<value", 0, 6, StringComparison.OrdinalIgnoreCase) == 0 && v + 6 < text.Length
            && (text[v + 6] == '>' || char.IsWhiteSpace(text[v + 6])))
        {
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

        if (v < text.Length && text[v] != '<')
        {
            var end = text.IndexOf('<', v);
            childEnd = end < 0 ? text.Length : end;
            return v;
        }

        return from;
    }

    // A tag holds a credential when its name is a credential name (<Password value="x"/>, <ns:ApiKey ns:value="x"/>), or when a key / name / k / id
    // attribute names one (the last segment counts: AppSettings:ApiKey; "Authorization" is a credential header name).
    private static bool HoldsCredentialName(string text, string tagName, List<XmlAttr> attributes)
    {
        if (CredentialName.IsMatch(tagName))
        {
            return true;
        }

        foreach (var attribute in attributes)
        {
            if (attribute.ValueLength <= 0 || (!attribute.Name.Equals("key", StringComparison.OrdinalIgnoreCase) && !attribute.Name.Equals("name", StringComparison.OrdinalIgnoreCase)
                && !attribute.Name.Equals("k", StringComparison.OrdinalIgnoreCase) && !attribute.Name.Equals("id", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var setting = LastSegment(text.Substring(attribute.ValueStart, attribute.ValueLength));
            if (CredentialName.IsMatch(setting) || setting.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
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
            var tagEnd = ScanTag(input, start.Index + start.Length, attributes);
            if (!HoldsCredentialName(input, start.Value.Substring(1), attributes))
            {
                // Resume just after "<name", never after the tag: a tag nested in or following this one (an unclosed quote above it, a '>' inside a
                // value) is always looked at. The regions scanned are disjoint (a quoted run stops at the next tag), so this stays linear.
                position = start.Index + start.Length;
                continue;
            }

            position = tagEnd;
            foreach (var attribute in attributes)
            {
                // The value / v attribute, and any attribute whose quote was never closed (the value could not be located: mask to where the run stopped).
                if (attribute.ValueLength > 0 && (attribute.Unterminated || LastSegment(attribute.Name).Equals("value", StringComparison.OrdinalIgnoreCase)
                    || LastSegment(attribute.Name).Equals("v", StringComparison.OrdinalIgnoreCase)))
                {
                    pending.Add((attribute.ValueStart, attribute.ValueLength));
                }
            }

            // <setting name="client_secret"><value>x</value></setting>, <entry key="password">x</entry>: the text content that follows is masked.
            if (IsSettingTag(start.Value) && position >= 2 && input[position - 1] == '>' && input[position - 2] != '/' && !CredentialName.IsMatch(start.Value.Substring(1)))
            {
                var childStart = SettingContent(input, position, out var childEnd);
                if (childEnd > childStart && input.Substring(childStart, childEnd - childStart).Trim().Length > 0)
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
    private static readonly Regex Email = new(@"(?<![^\s@<>""',;])[^\s@<>""',;]+(?:@|%40)[^\s@<>""',;]+", RegexOptions.Compiled, Timeout);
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
            masked = AuthorizationAny.Replace(masked, MaskAuthorization);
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
