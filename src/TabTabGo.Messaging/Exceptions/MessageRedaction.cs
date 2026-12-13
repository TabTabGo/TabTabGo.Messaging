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
    // A backstop, not a budget. The input is capped at MaxInput characters and every expression and scanner below is linear, so a call costs
    // milliseconds (measured: the worst warm 4,000-character probe 2.6-3.3 ms; a cold first full call, which JIT-compiles every expression, up to about
    // 190 ms). A deadline of 200 ms covered the JIT of a cold expression and any time the thread was descheduled, so the result depended on machine load
    // (observed load averages of 300-490; the worst single call measured under that load took 500 ms, so this value must not be shortened): the one second here only stops a pathological input nobody foresaw, and the static constructor pays the
    // cold-start cost outside any match deadline.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    // Runs every expression over a sample once. A timeout is ignored: the filter then fails closed on the real call, as always.
    private const string WarmupSample =
        "password=hunter2 {\"token\":\"t\",\"t\\u006fken\":\"t\"} {\\\"password\\\":\\\"p\\\",\\\"x\\\":{\\\"secret\\\":1}} " +
        "Bearer abc.def Authorization: Basic dXNlcjpwYXNz Basic dXNlcjpwYXNzd29yZA== SG.abcdefghij.klmnopqrstu SG.abcdefgh " +
        "ExponentPushToken[abc] bob@example.org john%40example.org +971 50 123 4567 HTTP/1.1 500 8.0.400 10.0.5.12 12/34/56/78 " +
        "Authorization: Foo invalid abc123 Authorization: Token x1, Digest r=\"y\" {\"Authorization\":\"Token x\"} ?a=1%26sig%3Dx " +
        "<add key=\"ApiKey\" value=\"x\"/> <ns:Password Type=\"t\">p</ns:Password> <Password><![CDATA[p]]></Password> <Authorization>t</Authorization> " +
        "<setting name=\"client_secret\"><value>v</value></setting> <entry k=\"password\" v=\"x\"/> The MAC signature found in the HTTP request 'ab' is x " +
        "AccountKey=abc;EndpointSuffix=x x-functions-key: k master_key=k {\\\"Authorization\\\":\\\"Token x\\\"} <item><key>k</key><value>v</value></item> " +
        "{\\\\\\\"password\\\\\\\":\\\\\\\"x\\\\\\\"} Authorization: Token\nx " +
        "Authorization: Bearer a, x-request-id: 5f3a, request-id: ab, x-correlation-id: ab, correlation-id: ab, trace-id: ab, x-amzn-requestid: ab, x-ms-request-id: ab, " +
        "retry-after: 5, content-length: 12, content-type: text/html, date: Wed, 21 Oct 2026 07:28:00 GMT, " +
        "traceparent: 00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01, cf-ray: 8a1b2c3d4e5f6071-FRA";

    static MessageRedaction()
    {
        // Nothing here may ever throw: an exception from a static constructor would break the type for the life of the process.
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                if (Redact(WarmupSample) != "[redacted]")
                {
                    return;
                }
            }
        }
        catch (Exception)
        {
            // The warm-up is an optimisation only.
        }
    }
    // Bearer tokens and SendGrid keys. A Bearer token is everything up to white space, a comma, a semicolon, a quote or the start of markup (a '<' followed by a
    // letter, '_', '/', '!' or '?': a closing or following tag is never part of the token), whatever other characters it holds, so no tail of it survives; the separator may be white space, ':' or '=', with or without white space after it.
    // (Expo push tokens, JSON / key=value pairs whose key names a credential and the rest are masked by the expressions below.)
    private static readonly Regex[] SecretPatterns =
    {
        new(@"(?i)\bBearer(?:[ \t]*[:=][ \t]*|[ \t]+)(?:[^\s,;""'<]|<(?![/!?A-Za-z_]))+", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        // The second alternative is a key cut by the input cap: SG. and any 1+ key characters up to the end of the input (anchored there, so
        // ordinary dotted names inside the text, SG.Models.Foo followed by a space or punctuation, are left alone).
        new(@"\bSG\.[\w\-]{8,}\.[\w\-]{8,}|\bSG\.[\w.\-]+\z", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
    };
    // The closing bracket is optional at the very end of the input: the input cap can cut the token in half.
    private static readonly Regex ExpoToken = new(@"Expo(?:nent)?PushToken\[[^\]]*(?:\]|\z)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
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
    private static readonly string KeysDotted = Keys.Replace(@"[\w-]*", @"[\w.:-]*").Replace("|sig|signature|pass|key|", "|(?:[\\w.:-]*[:.])?(?:sig|signature|pass|key)|");
    // A quoted value, with escaped quotes inside it; or an unterminated quote, which masks to the end of the line.
    private const string Quoted = @"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|[""'][^\r\n]*";
    // JSON context ("key": value, 'key'=value): an unquoted value is a literal, so it ends at a comma or white space, and the closing
    // brackets that follow it are kept; anything else inside it is part of the value.
    private static readonly Regex JsonKeyValue = new(
        @"(?i)(?<prefix>([""'])(" + KeysDotted + @")\1\s*[=:]\s*)(?<value>" + Quoted + @"|[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // A JSON key written with \uXXXX escapes ("t\u006fken"): the key is decoded and tested against the same credential-name
    // expression, so an escape cannot hide a credential name. The expression matches the key and its separator only; the value is read
    // (ValueAtQuoted) only when the decoded key is a credential name, so a key that decodes to another name consumes nothing and the
    // scan goes on inside its value, where a nested credential pair is found like any other.
    private static readonly Regex JsonEscapedKey = new(
        @"(?i)(?<prefix>([""'])(?<key>[\w-]*(?:\\{1,2}u[0-9a-f]{4}[\w-]*)+)\1\s*[=:]\s*)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex ValueAtQuoted = new(
        @"\G(?<value>" + Quoted + @"|[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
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
        @"(?i)(?<prefix>\\""(?<key>(?:" + KeysDotted + @")|[\w-]*(?:\\{1,2}u[0-9a-f]{4}[\w-]*)+)\\""\s*[=:]\s*)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // The same for JSON serialised more than once: a quote preceded by a run of backslashes of ANY length (\\\"key\\\", \\\\\\\"key\\\\\\\", ...). Each run is matched whole
    // (atomic, only from its first backslash), so the scan is linear, and the run before the key and the run after it need not be equal (double
    // serialisation produces both). The value is read by MaskDeepEscaped: up to the same run of backslashes and a quote as its opening one, or to the end of
    // the line when that is never found (fail closed).
    private static readonly Regex DeepEscapedKey = new(
        @"(?i)(?<![\\])(?<prefix>(?<bs1>(?>\\+))[""'](?<key>[\w.:-]*(?:\\+u[0-9a-fA-F]{4}[\w.:-]*)+|" + KeysDotted + @"|(?:[\w.:-]*[:.])?(?:Proxy-)?Authorization)(?<bs2>(?>\\+))[""']\s*[=:]\s*)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex ValueAtEscapedQuote = new(
        @"\G(?<value>\\""(?:[^\\\r\n]|\\\\\\""|\\\\\\\\|\\\\[^\\\r\n""]|\\[^\\\r\n""])*\\""|\\""[^\r\n]*|(?!\\)[^\s,]+?(?=[}\])]*(?:[\s,]|$)))", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex UnicodeEscape = new(@"\\+u([0-9a-fA-F]{4})", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex CredentialName = new(@"(?i)^(?:" + KeysDotted + @")$", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // key=value, key: value (form, query, log text): the name may follow an encoded separator (...%26sig%3Dx: after %26 a plain \b would not fire). An unquoted value is everything up to the next white space, so a credential that
    // contains '}', ']', ')', '>' or '&' is masked whole (when in doubt, more is masked).
    // A line break after the separator does not let the value be the NEXT line's field name ("token:" newline "x-api-key: v": that line is a field of its own).
    private const string FieldStart = @"[A-Za-z0-9_.-]+[ \t]*(?:=(?=[^=\r\n])|:[ \t]+(?=\S))";
    private static readonly Regex PlainKeyValue = new(
        @"(?i)(?<prefix>(?:(?<![\w-])|(?<=%[0-9A-Fa-f]{2}))(" + Keys + @")\s*(?:[=:]|%3[AD])(?:[ \t]*|\s+(?!" + FieldStart + @")))(?<value>" + Quoted + @"|\S+)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // "Authorization: Basic <token>": whatever token follows is masked, whether or not it looks like base64 (a header is a credential
    // by construction). The bare-word rule below is the one that needs the base64 look.
    private static readonly Regex AuthorizationBasic = new(@"(?i)\bAuthorization\s*[:=]\s*Basic[ \t]+(?:[^\s,;""'<]|<(?![/!?A-Za-z_]))+", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // "Authorization: <value>" (also a quoted JSON key, "Authorization":"Token x", or the serialised form \"Authorization\":\"Token x\": then the value
    // ends at a quote). The value also ends where the next Authorization / Proxy-Authorization header starts on the same line; that header is a
    // match of its own, so every header restarts the rule at its first token. The value is read token by token
    // (MaskAuthorization); a token that ends in a comma ends a challenge / credential of a list. A scheme whose credentials are a list (Digest,
    // AWS4-HMAC-SHA256, OAuth, Hawk, SharedKey) masks the rest of the value; a single-token scheme (Token, Api-Key, Key, Bot, JWT, GoogleLogin, AWS,
    // Basic, ..., with an optional colon after it) masks its token; any other first token is masked together with the one after it unless that one is,
    // whole, a common English word (required, header, missing, ...; nothing credential-like). Later tokens of a challenge are masked when they look
    // opaque (a digit but not only digits, an upper-case letter after the first character together with a lower-case one, or a run of 20 or more
    // base64 / hex-ish characters anywhere in the token: a glued quote, bracket or tag does not hide it). Plain prose stays ("Authorization: required header missing; request id abc-def failed ...").
    private const string SingleSchemePattern = "Token|Negotiate|NTLM|ApiKey|Api-Key|Splunk|App|SSWS|Key|Klaviyo-API-Key|Bot|Bearer-Token|JWT|GenieKey|X-Api-Key|AWS|GoogleLogin|Zoho-oauthtoken|Bearer|Basic";

    // The value of a header on the SAME line (a scheme alone at the end of a line is handled by MaskNextLine, before this rule). In plain JSON the value ends at the
    // first unescaped quote; when that quote is followed by more text (an unescaped quote inside the value: invalid JSON), the "tail" group keeps masking up to the
    // next separator (white space, comma, closing bracket) or the end of the line.
    private static readonly Regex AuthorizationAny = new(
        @"(?i)(?<prefix>\bAuthorization(?:(?>\\*)[""'])?\s*[:=](?>\s*)(?<q>(?<qb>(?>\\+))?(?<qc>[""']))?)"
        + @"(?<value>(?(q)(?(qb)(?:(?!\b(?:Proxy-)?Authorization(?:(?>\\*)[""'])?\s*[:=])(?:(?!\k<qc>)[^\\\r\n]|(?>\\+)(?!\k<qc>)))+"
        + @"|(?:(?!\b(?:Proxy-)?Authorization(?:(?>\\*)[""'])?\s*[:=])(?:(?!\k<qc>)[^\\\r\n]|\\[^\r\n]))+)"
        + @"|(?:(?!\b(?:Proxy-)?Authorization(?:(?>\\*)[""'])?\s*[:=])[^\r\n])+))"
        + @"(?<tail>(?(q)(?(qb)(?!)|\k<qc>(?=[^\s,}\]])[^\s,}\]]*)|(?!)))?", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);

    // Header labels whose value has a fixed, non-secret shape. After a comma the value after such a label is kept ONLY when it matches the label's shape
    // (a UUID or plain hex id, digits, a MIME type, a date, the W3C traceparent form, a cf-ray id); any other value goes through the normal rules. Free-text
    // labels (error, message, status, host, ...) are not in the list, because their text can carry a credential. Each shape is anchored (\G) and linear; the
    // value must end at a comma, white space or the end.
    private const string Boundary = @"(?=[,\s]|$)";

    // A canonical UUID (8-4-4-4-12), or a hex string of at most 16 characters: a longer hex string could be a key or an HMAC.
    private const string HexId = @"\G(?:[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|[0-9a-fA-F]{1,16})" + Boundary;

    // A MIME type whose top-level type is a registered one, with a short subtype and, at most, charset and q parameters (a boundary can be opaque).
    private const string MimeType = @"\G(?:application|audio|font|image|message|model|multipart|text|video|example)/[A-Za-z0-9.+-]{1,40}"
        + @"(?:;[ \t]*(?:charset=[A-Za-z0-9-]{1,20}|q=[01](?:\.\d{1,3})?))*" + Boundary;

    private const string HttpDate = @"[A-Za-z]{3}, \d{2} [A-Za-z]{3} \d{4} \d{2}:\d{2}:\d{2} GMT";

    private const string IsoDate = @"\d{4}-\d{2}-\d{2}(?:[T ]\d{2}:\d{2}(?::\d{2}(?:\.\d{1,9})?)?(?:Z|[+-]\d{2}:?\d{2})?)?";

    private static readonly Dictionary<string, Regex> LabelShapes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["x-request-id"] = new Regex(HexId, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["request-id"] = new Regex(HexId, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["x-correlation-id"] = new Regex(HexId, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["correlation-id"] = new Regex(HexId, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["trace-id"] = new Regex(HexId, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["x-amzn-requestid"] = new Regex(HexId, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["x-ms-request-id"] = new Regex(HexId, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["traceparent"] = new Regex(@"\G00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}" + Boundary, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["cf-ray"] = new Regex(@"\G[0-9a-f]{16}-[A-Za-z]{3}" + Boundary, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["retry-after"] = new Regex(@"\G(?:\d{1,10}|" + HttpDate + @")" + Boundary, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["content-length"] = new Regex(@"\G\d{1,10}" + Boundary, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["content-type"] = new Regex(MimeType, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
        ["date"] = new Regex(@"\G(?:" + HttpDate + "|" + IsoDate + @")" + Boundary, RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout),
    };

    private static readonly HashSet<string> SingleTokenSchemes = new(SingleSchemePattern.Split('|'), StringComparer.OrdinalIgnoreCase);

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
        // A parameter token (boundary=abc..., response=xyz): the text after the '=' is a value, not prose.
        var equals = token.IndexOf('=');
        if (equals >= 0 && token.Length - equals - 1 >= 4)
        {
            return true;
        }

        var digits = false;
        var onlyDigits = true;
        var lower = false;
        var upperAfterFirst = false;
        var run = 0;
        var longestRun = 0;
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
            if (char.IsLetterOrDigit(c) || c == '+' || c == '/' || c == '=' || c == '.' || c == '_' || c == '~' || c == '-')
            {
                run++;
                longestRun = Math.Max(longestRun, run);
            }
            else
            {
                run = 0;
            }
        }

        // A token of only digits is left to the number rule ("error code 21211" appears as "[number]").
        return !onlyDigits && (digits || (lower && upperAfterFirst) || longestRun >= 20);
    }

    private static string MaskAuthorization(Match m)
    {
        var value = m.Groups["value"].Value;
        var result = new StringBuilder(m.Groups["prefix"].Value);
        var keepLabel = string.Empty; // after a comma and an allow-listed label (x-request-id:): the value that follows is kept when it has the label's shape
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

            // The value of an allow-listed label, when it has the label's shape (a date spans several tokens): kept as it is, up to its comma.
            if (keepLabel.Length > 0 && segmentToken == 1)
            {
                var shape = LabelShapes[keepLabel].Match(value, tokenStart);
                keepLabel = string.Empty;
                if (shape.Success)
                {
                    var end = tokenStart + shape.Length;
                    var endsWithComma = end < value.Length && value[end] == ',';
                    if (endsWithComma)
                    {
                        end++;
                    }

                    result.Append(space).Append(value, tokenStart, end - tokenStart);
                    position = end;
                    previousMasked = false;
                    previousComma = endsWithComma;
                    segmentToken = endsWithComma ? 0 : segmentToken + 1;
                    kind = endsWithComma ? 0 : kind;
                    continue;
                }
            }

            var token = value.Substring(tokenStart, position - tokenStart);
            var comma = kind != 2 && token.EndsWith(",", StringComparison.Ordinal);
            var core = comma ? token.Substring(0, token.Length - 1) : token;
            bool mask;
            if ((segmentToken >= 2 || (segmentToken == 1 && kind == 0)) && kind != 2 && (SingleTokenSchemes.Contains(core.TrimEnd(':')) || ListSchemes.Contains(core.TrimEnd(':'))))
            {
                segmentToken = 0; // a scheme keyword inside a segment starts a new credential: the scheme check is never skipped
                keepLabel = string.Empty;
            }

            if (segmentToken == 0)
            {
                var scheme = core.TrimEnd(':');
                kind = SingleTokenSchemes.Contains(scheme) ? 1 : ListSchemes.Contains(scheme) ? 2 : 0;
                if (kind != 0)
                {
                    keepLabel = string.Empty;
                    mask = false;
                }
                else if (previousComma && core.EndsWith(":", StringComparison.Ordinal) && LabelShapes.ContainsKey(core.Substring(0, core.Length - 1)))
                {
                    // A header label with a fixed value shape (x-request-id:, retry-after:, ...): its value is kept when it has that shape.
                    keepLabel = core.Substring(0, core.Length - 1);
                    mask = false;
                }
                else
                {
                    mask = core != "[secret]";
                }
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
                keepLabel = string.Empty; // nothing carries over a comma
            }
            else
            {
                segmentToken++;
            }
        }

        // An unescaped quote inside a plain-JSON value: the closing quote is kept and everything after it up to the next separator is masked.
        var tail = m.Groups["tail"];
        if (tail.Success)
        {
            result.Append(tail.Value[0]).Append("[secret]");
        }

        return result.ToString();
    }

    // A header or scheme followed by NOTHING credential-like on its own line (end of the line after optional spaces / tabs and an optional ':' or '='):
    // "Authorization: Token", "Authorization: Bearer=", "Bearer ", "Basic:". The next line is then the credential, UNLESS it clearly starts a new field. Rather than guess
    // which characters a credential may hold, the rule is fail closed: the WHOLE next line (from its first non-blank character to its end, the line break stays) is masked,
    // except that it stops before markup: a '<' that starts a tag (a letter, '_', '/', '!' or '?' after it) and the rest of the line stay, to be read by the other rules.
    // A next line starts a field, and is left to the other rules, only when it is blank, or begins with '<' or '{', or with a quoted JSON key ("name": / \"name\"=),
    // or with a '[' followed by '[', '{', a quote, ']' or white space, or is a "name=value" / "name: value" pair (a name of letters, digits and - _ . ; for ':' a space
    // and a value must follow). A bare token followed by ": x" therefore counts as a field (documented residual). A next line that is itself such an opener is
    // examined too, so "Bearer" lines can chain. A stand-alone Bearer / Basic counts anywhere; any other single-token scheme only on a line that mentions Authorization.
    private static readonly Regex DanglingScheme = new(@"(?i)\b(?<s>" + SingleSchemePattern + @")[ \t]*[:=]?[ \t]*(?=\r?\n)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex FieldName = new(@"\G[A-Za-z0-9_.-]+[ \t]*(?:=(?=[^=\r\n])|:[ \t]+(?=\S))", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex FieldQuotedKey = new(@"\G\\*[""'][^\r\n""']*\\*[""'][ \t]*[:=]", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);

    private static bool StartsField(string text, int first, int lineEnd)
    {
        var c = text[first];
        if (c == '<' || c == '{')
        {
            return true;
        }

        if (c == '[')
        {
            return first + 1 < lineEnd && "[{\"' ]\t".IndexOf(text[first + 1]) >= 0;
        }

        if (c == '"' || c == '\'' || c == '\\')
        {
            return FieldQuotedKey.IsMatch(text, first);
        }

        return FieldName.IsMatch(text, first);
    }

    private static string MaskNextLine(string input)
    {
        var result = new StringBuilder();
        var masked = false;
        var copied = 0;
        var position = 0;
        while (position < input.Length)
        {
            var m = DanglingScheme.Match(input, position);
            if (!m.Success)
            {
                break;
            }

            var scheme = m.Groups["s"].Value;
            var standAlone = scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase);
            var newline = m.Index + m.Length; // at the '\r' or '\n'
            var lineBegin = newline + (input[newline] == '\r' ? 2 : 1);
            if (!standAlone)
            {
                var lineStart = input.LastIndexOfAny(new[] { '\r', '\n' }, m.Index) + 1;
                if (input.IndexOf("Authorization", lineStart, m.Index - lineStart, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    position = Math.Min(lineBegin, input.Length);
                    continue;
                }
            }

            position = Math.Min(lineBegin, input.Length); // the next line is examined too, so a chain of openers masks each line after it
            if (lineBegin >= input.Length)
            {
                break;
            }

            var lineEnd = EndOfLine(input, lineBegin);
            var first = lineBegin;
            while (first < lineEnd && (input[first] == ' ' || input[first] == '\t'))
            {
                first++;
            }

            if (first >= lineEnd || StartsField(input, first, lineEnd))
            {
                continue; // blank, or a new field: the other rules read it
            }

            // Masked up to the end of the line, but never into markup: a '<' that starts a tag (the same test as the end of a Bearer token) and what follows stay, so a
            // credential element that starts on this line is read by its own rules. White space before that point stays too.
            var end = lineEnd;
            for (var i = first; i + 1 < lineEnd; i++)
            {
                if (input[i] == '<' && (input[i + 1] == '/' || input[i + 1] == '!' || input[i + 1] == '?' || input[i + 1] == '_' || (input[i + 1] | 0x20) >= 'a' && (input[i + 1] | 0x20) <= 'z'))
                {
                    end = i;
                    break;
                }
            }

            while (end > first && (input[end - 1] == ' ' || input[end - 1] == '\t'))
            {
                end--;
            }

            masked = true;
            result.Append(input, copied, first - copied).Append("[secret]");
            copied = end;
        }

        return masked ? result.Append(input, copied, input.Length - copied).ToString() : input;
    }

    // XML / SOAP element form: <Password>x</Password>, <ApiKey attr="1">x</ApiKey>, any letter case, white space (also new lines) around
    // the value, an entity-encoded value (&#x68;unter2: the text up to the next tag is masked whole). A CDATA section is masked with its
    // wrapper, to the closing ]]> (the first one: a "]]" inside the data does not end it) or, when it is never closed, to the end of the
    // input. Text, CDATA sections and comments that follow one another are masked together (<Password><!---->x</Password>). The scan visits each
    // character once, so it is linear, and a match consumes what it scanned. Authorization / Proxy-Authorization are credential element names too.
    private const string XmlContentRun = @"(?:(?:<!\[CDATA\[[\s\S]*?(?:\]\]>|\z)|<!--[\s\S]*?(?:-->|\z)|[^<\s][^<]*)\s*)+";

    private static readonly Regex XmlElement = new(
        @"(?i)(?<prefix><(?:[\w.-]+:)?(?:" + KeysDotted + @")(?:\s[^<>]*)?(?<!/)>\s*)"
        + @"(?<value>" + XmlContentRun + @")", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);

    // <Authorization>, <h:Proxy-Authorization>: everything up to the matching closing tag, across lines (a scheme and its credential may be on separate lines), else
    // to the end of the input (fail closed; the input is capped); a tag inside it does not end the value. An empty element is left alone.
    private static readonly Regex AuthorizationElement = new(
        @"(?i)(?<prefix><(?:[\w.:-]*[:.])?(?:Proxy-)?Authorization(?:\s[^<>]*)?(?<!/)>(?>\s*))"
        + @"(?<value>(?:(?!</(?:[\w.-]+:)?(?:Proxy-)?Authorization\s*>)[\s\S])+)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // Attribute-style pairs: <add key="ApiKey" value="x"/>, <param name="password" value="x"/>. When a key / name attribute of a tag holds
    // a credential name, the value attribute of the same tag is masked, in either order. The tag is read by a small scanner that follows the
    // quoting (a '>' inside "..." or '...' does not end the tag; an unquoted value ends at white space or '>'), once from left to right, so it is
    // linear: it resumes after the end it found. Fail closed: an attribute whose quote is never closed is masked to the end of the line.
    private static readonly Regex XmlTagStart = new(@"<[\w:.-]+(?=\s)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);

    private readonly struct XmlAttr
    {
        public XmlAttr(string name, int valueStart, int valueLength, bool unterminated, char quote = '\0')
        {
            Quote = quote;
            Name = name;
            ValueStart = valueStart;
            ValueLength = valueLength;
            Unterminated = unterminated;
        }

        public char Quote { get; }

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
    private static int QuoteRunEnd(string text, int from, char quote, bool lineMode, out bool closed)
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

            if (!lineMode && c == '<' && i + 1 < text.Length && (char.IsLetterOrDigit(text[i + 1]) || text[i + 1] == '_' || text[i + 1] == ':' || text[i + 1] == '.'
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
    private static int ScanTag(string text, int i, List<XmlAttr> attributes, bool lineMode)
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
                var strayEnd = QuoteRunEnd(text, i + 1, c, lineMode, out var strayClosed);
                if (!strayClosed)
                {
                    attributes.Add(new XmlAttr(string.Empty, i + 1, strayEnd - (i + 1), true, c));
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
                var close = QuoteRunEnd(text, j + 1, quote, lineMode, out var closed);
                if (!closed)
                {
                    attributes.Add(new XmlAttr(name, j + 1, close - (j + 1), true, quote));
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

            // value=abc/> and name=Password/ > : a '/' that ends the value belongs to the tag, not to the value.
            while (k - j > 1 && text[k - 1] == '/' && (k >= text.Length || text[k] == '>' || char.IsWhiteSpace(text[k])))
            {
                k--;
            }

            attributes.Add(new XmlAttr(name, j, k - j, false));
            i = k;
        }

        return text.Length;
    }

    // HTML void elements have no content: the text after <input name="password" value="x"> is not the value.
    private static bool IsVoidElement(string tagName)
    {
        var local = LastSegment(tagName);
        foreach (var name in new[] { "input", "meta", "link", "img", "br", "hr", "source", "area", "base", "col", "embed", "track", "wbr" })
        {
            if (local.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string LastSegment(string name) => name.Substring(name.LastIndexOfAny(new[] { ':', '.', '/' }) + 1);

    private static bool IsAuthorizationName(string name) =>
        name.Equals("Authorization", StringComparison.OrdinalIgnoreCase) || name.Equals("Proxy-Authorization", StringComparison.OrdinalIgnoreCase);

    private static bool IsHolderAttribute(string name)
    {
        var local = LastSegment(name);
        return local.Equals("key", StringComparison.OrdinalIgnoreCase) || local.Equals("name", StringComparison.OrdinalIgnoreCase)
            || local.Equals("k", StringComparison.OrdinalIgnoreCase) || local.Equals("id", StringComparison.OrdinalIgnoreCase);
    }

    // The end of a run of text, CDATA sections and comments that follow one another, from `start`: it stops at the next element or closing tag; a comment or
    // CDATA section that is never closed runs to the end of the input (fail closed).
    private static int ContentRunEnd(string text, int start)
    {
        var i = start;
        while (i < text.Length)
        {
            if (string.Compare(text, i, "<!--", 0, 4, StringComparison.Ordinal) == 0)
            {
                var end = text.IndexOf("-->", i + 4, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 3;
            }
            else if (string.Compare(text, i, "<![CDATA[", 0, 9, StringComparison.OrdinalIgnoreCase) == 0)
            {
                var end = text.IndexOf("]]>", i + 9, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 3;
            }
            else if (text[i] == '<')
            {
                break;
            }
            else
            {
                var end = text.IndexOf('<', i);
                i = end < 0 ? text.Length : end;
            }
        }

        return i;
    }

    // The content of a credential-naming setting, from `from` (just after its start tag) to its closing tag: every run of text, CDATA sections and comments
    // is added to `ranges` (white space alone is not), the child elements are stepped into (their start and end tags are kept, nested children included, so a
    // comment or CDATA section in front of a child hides nothing), and the scan stops at the closing tag of the setting or at the end of the input. A start tag
    // that is never closed masks to the end of its line; a comment or CDATA section that is never closed runs to the end of the input. Bounded by the input cap: each character is
    // read once per setting, and nested credential settings rescan their content (quadratic in the tag count, about 1.5 ms at the 4,000-character cap).
    private static void SettingRanges(string text, int from, List<(int Start, int Length)> ranges)
    {
        var depth = 0;
        var i = from;
        while (i < text.Length)
        {
            var end = ContentRunEnd(text, i);
            var first = i;
            while (first < end && char.IsWhiteSpace(text[first]))
            {
                first++;
            }

            if (first < end)
            {
                ranges.Add((first, end - first));
            }

            i = end;
            if (i + 1 >= text.Length)
            {
                break;
            }

            var gt = text.IndexOf('>', i + 1);
            if (text[i + 1] == '/')
            {
                // A closing tag: the setting's own ends the scan, a child's closes one level.
                if (depth == 0 || gt < 0)
                {
                    break;
                }

                depth--;
                i = gt + 1;
            }
            else if (char.IsLetter(text[i + 1]))
            {
                if (gt < 0)
                {
                    var eol = EndOfLine(text, i);
                    ranges.Add((i, eol - i));
                    break;
                }

                if (text[gt - 1] != '/')
                {
                    depth++;
                }

                i = gt + 1;
            }
            else
            {
                // <?xml ...?>, <!DOCTYPE ...>: markup that carries no content.
                if (gt < 0)
                {
                    break;
                }

                i = gt + 1;
            }
        }
    }

    // A tag holds a credential when its name is a credential name (<Password value="x"/>, <ns:ApiKey ns:value="x"/>, <h:Authorization>), or when a
    // key / name / k / id attribute names one (the last segment counts: AppSettings:ApiKey, x:key; Authorization and Proxy-Authorization are
    // credential header names).
    private static bool HoldsCredentialName(string text, string tagName, List<XmlAttr> attributes)
    {
        if (CredentialName.IsMatch(tagName) || CredentialName.IsMatch(LastSegment(tagName)) || IsAuthorizationName(LastSegment(tagName)))
        {
            return true;
        }

        foreach (var attribute in attributes)
        {
            if (attribute.ValueLength <= 0 || !IsHolderAttribute(attribute.Name))
            {
                continue;
            }

            var setting = LastSegment(text.Substring(attribute.ValueStart, attribute.ValueLength));
            if (CredentialName.IsMatch(setting) || IsAuthorizationName(setting))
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
            var resume = -1;
            var tagName = start.Value.Substring(1);
            var tagEnd = ScanTag(input, start.Index + start.Length, attributes, false);
            var holdsCredential = HoldsCredentialName(input, tagName, attributes);
            if (!holdsCredential && attributes.Exists(a => a.Unterminated))
            {
                // A quoted run was cut by a '<' (or the end of the line): read the tag again with the quote closing at the next quote of the line.
                var again = new List<XmlAttr>();
                var againEnd = ScanTag(input, start.Index + start.Length, again, true);
                if (HoldsCredentialName(input, tagName, again))
                {
                    attributes.Clear();
                    attributes.AddRange(again);
                    tagEnd = againEnd;
                    holdsCredential = true;

                    // A tag start inside the stray run (<a " <add value="x" key="ApiKey"/>) is a real tag of its own: the scan resumes right after this
                    // tag's name, never past it, so that tag is read too (the ranges masked twice are merged).
                    var inner = XmlTagStart.Match(input, start.Index + start.Length);
                    if (inner.Success && inner.Index < tagEnd)
                    {
                        resume = start.Index + start.Length;
                    }
                }
            }

            if (!holdsCredential)
            {
                // Resume just after "<name", never after the tag: a tag nested in or following this one (an unclosed quote above it, a '>' inside a
                // value) is always looked at. The regions scanned are disjoint (a quoted run stops at the next tag), so this stays linear.
                position = start.Index + start.Length;
                continue;
            }

            position = resume >= 0 ? resume : tagEnd;
            foreach (var attribute in attributes)
            {
                var local = LastSegment(attribute.Name);
                var isValue = local.Equals("value", StringComparison.OrdinalIgnoreCase) || local.Equals("v", StringComparison.OrdinalIgnoreCase);
                if (!attribute.Unterminated && !(isValue && attribute.ValueLength > 0))
                {
                    continue;
                }

                var length = attribute.ValueLength;
                if (attribute.Unterminated)
                {
                    // The quoted run stopped at a '<' (a tag, a CDATA section, a comment, a raw '<' inside the value) or at the end of the line. The tag
                    // holds a credential, so mask more: to a closing quote that is not escaped when there is one on the same line, else (fail closed) to the end of the
                    // line. The next tag is still scanned on its own (the ranges are merged below).
                    var stop = attribute.ValueStart + length;
                    var eol = EndOfLine(input, stop);
                    var closing = -1;
                    for (var scan = stop; attribute.Quote != '\0' && scan < eol; scan++)
                    {
                        // A quote preceded by a backslash is an escaped quote inside the value, not its end.
                        if (input[scan] == attribute.Quote && input[scan - 1] != '\\')
                        {
                            closing = scan;
                            break;
                        }
                    }

                    length = (closing >= 0 ? closing : eol) - attribute.ValueStart;
                }

                if (length > 0)
                {
                    pending.Add((attribute.ValueStart, length));
                }
            }

            // <setting name="client_secret"><value>x</value></setting>, <entry key="password">x</entry>: the text content that follows is masked.
            if (!IsVoidElement(tagName) && position >= 2 && input[position - 1] == '>' && input[position - 2] != '/' && !CredentialName.IsMatch(LastSegment(tagName))
                && !IsAuthorizationName(LastSegment(tagName)))
            {
                SettingRanges(input, position, pending);
            }

        }

        // The ranges of different tags can overlap (a masked value that runs over the start of the next tag): apply them in order, merged.
        pending.Sort((x, y) => x.Start.CompareTo(y.Start));
        foreach (var (maskStart, maskLength) in pending)
        {
            if (maskStart < copied)
            {
                copied = Math.Max(copied, maskStart + maskLength);
                continue;
            }

            masked = true;
            result.Append(input, copied, maskStart - copied).Append("[secret]");
            copied = maskStart + maskLength;
        }

        return masked ? result.Append(input, copied, input.Length - copied).ToString() : input;
    }

    // <item><key>password</key><value>x</value></item> and <Name>Password</Name><Value>x</Value>: a key / name element that names a credential, directly
    // followed by a value / string element, masks that element's content.
    private static readonly Regex SiblingPair = new(
        @"(?i)(?<prefix><(?:[\w.-]+:)?(?:key|name)(?:\s[^<>]*)?(?<!/)>(?<k>[^<>]*)</(?:[\w.-]+:)?(?:key|name)>"
        + @"(?:\s|<!--(?:(?!-->)[^<])*-->)*"
        + @"(?:<(?:[\w.-]+:)?type(?:\s[^<>]*)?(?<!/)>[^<]*</(?:[\w.-]+:)?type>(?:\s|<!--(?:(?!-->)[^<])*-->)*)?"
        + @"<(?:[\w.-]+:)?(?:value|string|val|v|data)(?:\s[^<>]*)?(?<!/)>\s*)"
        + @"(?<value>" + XmlContentRun + @")", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);

    private static string MaskSiblingPair(Match m)
    {
        var setting = LastSegment(m.Groups["k"].Value.Trim());
        return CredentialName.IsMatch(setting) || IsAuthorizationName(setting) ? m.Groups["prefix"].Value + "[secret]" : m.Value;
    }

    // Azure Storage: The MAC signature found in the HTTP request '<sig>' is not the same as any computed signature.
    private static readonly Regex MacSignature = new(
        @"(?i)(?<prefix>MAC\s+signature\s+found\s+in\s+the\s+HTTP\s+request\s+['""]?)(?<value>[^'""\s]+)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // A bare "Basic <token>": a token that looks like base64 (a digit, '=', '+', '/' or an upper-case letter after the first
    // character) is masked, so the word "Basic" followed by an ordinary word is left alone.
    private static readonly Regex BasicAuth = new(@"(?i)\bBasic[ \t]+[A-Za-z0-9+/]{8,}=*", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    private static readonly Regex Base64Looking = new(@"[0-9=+/]|(?<=.)[A-Z]", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // Also the URL-encoded form (john.doe%40example.com, mailto%3Ajohn%40example.com): %40 is an '@'.
    private static readonly Regex Email = new(@"(?<![^\s@<>""',;])[^\s@<>""',;]+(?:@|%40)[^\s@<>""',;]+", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // A dotted quad is an IPv4 address (10.0.5.12, 52.14.7.8): masked whatever its digit count, before the version allowlist below.
    private static readonly Regex IPv4 = new(@"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?!\.?\d)", RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);
    // Privacy first: any run of four or more digits (with any separators between them) is replaced. A small allowlist
    // keeps only "HTTP/1.1 503" and a three-group dotted version such as 8.0.400 that is not followed by another group or digit (a
    // four- or five-group dotted number is a phone number or an address, and is masked). '/' separates digits too (12/34/56/78). A "code" rule is deliberately absent: "Your verification code: 482913" must not survive; provider error codes travel in ErrorCode. Each repetition
    // consumes a digit, so the match is linear.
    private static readonly Regex Number = new(
        @"(?<keep>HTTP/\d\.\d\s\d{3}|\b\d{1,2}\.\d{1,2}\.\d{1,4}\b(?![.\-]?\d))|(?<num>\+?\d(?:[\s\-()./]*\d){3,})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant, Timeout);

    // The closing quote of an escaped value that opened with `run` backslashes and a quote: a quote preceded by EXACTLY `run` backslashes (a longer or a
    // shorter run is part of the secret: an escaped quote at another depth) and not followed by a letter or digit (an escaped quote of the same depth inside the
    // secret is followed by more of it). -1 when there is none before `limit`: the caller then masks to the end of the line. Each quote's run is counted once,
    // so this is linear.
    private static int ExactCloser(string text, int from, int run, int limit, char quote)
    {
        var q = limit > from ? text.IndexOf(quote, from, limit - from) : -1;
        while (q >= 0)
        {
            var slashes = 0;
            while (q - 1 - slashes >= 0 && text[q - 1 - slashes] == '\\')
            {
                slashes++;
            }

            if (slashes == run && (q + 1 >= text.Length || !char.IsLetterOrDigit(text[q + 1])))
            {
                return q - run;
            }

            var next = q + 1;
            q = next < limit ? text.IndexOf(quote, next, limit - next) : -1;
        }

        return -1;
    }

    private static string MaskDeepEscaped(string input)
    {
        var result = new StringBuilder();
        var masked = false;
        var copied = 0;
        var position = 0;
        while (position < input.Length)
        {
            var key = DeepEscapedKey.Match(input, position);
            if (!key.Success)
            {
                break;
            }

            var valueStart = key.Index + key.Length;
            position = valueStart;

            // The key may be written with \uXXXX escapes (any run of backslashes before the u): it is decoded and tested like a plain one. The cap of 1,024
            // characters applies to the DECODING only, never to the decision: a longer key cannot be classified cheaply, so its value is masked (fail closed).
            var rawKey = key.Groups["key"].Value;
            if (rawKey.Length <= 1024)
            {
                var decodedKey = DecodeEscapes(rawKey);
                if (!(CredentialName.IsMatch(decodedKey) || IsAuthorizationName(LastSegment(decodedKey))))
                {
                    continue;
                }
            }

            // The value: an opening run of backslashes and a quote, closed by the same run; otherwise an unquoted token.
            var run = 0;
            while (valueStart + run < input.Length && input[valueStart + run] == '\\')
            {
                run++;
            }

            if (run > 0 && valueStart + run < input.Length && (input[valueStart + run] == '"' || input[valueStart + run] == '\''))
            {
                var quote = input[valueStart + run];
                var quoteRun = new string('\\', run) + quote;
                var contentStart = valueStart + run + 1;
                var eol = EndOfLine(input, contentStart);
                var close = ExactCloser(input, contentStart, run, eol, quote);
                var closed = close >= 0;

                result.Append(input, copied, valueStart - copied).Append(quoteRun).Append("[secret]");
                masked = true;
                if (closed)
                {
                    result.Append(quoteRun);
                }

                copied = position = closed ? close + quoteRun.Length : eol;
            }
            else
            {
                var end = valueStart;
                while (end < input.Length && !char.IsWhiteSpace(input[end]) && input[end] != ',')
                {
                    end++;
                }

                if (end > valueStart)
                {
                    result.Append(input, copied, valueStart - copied).Append("[secret]");
                    masked = true;
                    copied = position = end;
                }
            }
        }

        return masked ? result.Append(input, copied, input.Length - copied).ToString() : input;
    }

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
                // A credential key whose value the expression cannot read (it starts with a backslash that is not an escaped quote, for example): fail closed,
                // mask the rest of the line when there is anything after the key.
                var lineEnd = EndOfLine(input, valueStart);
                if (input.Substring(valueStart, lineEnd - valueStart).Trim().Length > 0)
                {
                    masked = true;
                    result.Append(input, copied, valueStart - copied).Append("[secret]");
                    copied = position = lineEnd;
                }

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
            var masked = AuthorizationElement.Replace(capped, m => m.Groups["prefix"].Value + "[secret]");
            masked = MaskNextLine(masked);
            masked = ExpoToken.Replace(masked, "ExponentPushToken[redacted]");
            masked = SecretPatterns[0].Replace(masked, "Bearer [secret]");
            masked = SecretPatterns[1].Replace(masked, "[secret]");
            masked = AuthorizationBasic.Replace(masked, "Authorization: Basic [secret]");
            masked = AuthorizationAny.Replace(masked, MaskAuthorization);
            masked = MacSignature.Replace(masked, m => m.Groups["prefix"].Value + "[secret]");
            masked = SiblingPair.Replace(masked, MaskSiblingPair); // before XmlElement: it masks the content of <key>, which would hide the name
            masked = XmlElement.Replace(masked, m => m.Groups["prefix"].Value + "[secret]");
            masked = MaskAttributePairs(masked);
            masked = BasicAuth.Replace(masked, m => Base64Looking.IsMatch(m.Value.Substring(m.Value.LastIndexOfAny(new[] { ' ', '\t', '\r', '\n' }) + 1)) ? "Basic [secret]" : m.Value);
            // Only the value is replaced, so JSON keeps its shape ("password":"[secret]") and key=value keeps its separator.
            masked = JsonKeyValue.Replace(masked, MaskValue);
            masked = MaskKeyedValues(masked, JsonEscapedKey, ValueAtQuoted);
            masked = MaskKeyedValues(masked, EscapedQuoteKey, ValueAtEscapedQuote);
            masked = MaskDeepEscaped(masked);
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
