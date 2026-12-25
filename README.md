# TabTabGo.Messaging

Port-and-adapter packages for outbound and inbound messaging: email (SMTP, IMAP, SendGrid), text (Twilio SMS and
WhatsApp, SmartSmsGateway), push (Expo) and queues (Azure Storage). Used by Lisa 2, VPortal and Techio EPMi.

> **Do not use 8.0.0.** `NotificationManager` never sends a notification, text `SendMessage` without a message
> service throws, and the IMAP client still accepts any server certificate in 8.0.0 (all fixed in 8.0.1).
> **8.0.1 is the first usable line**; migrate straight to 8.0.1 (`--new-version 8.0.1` for the migration script).
>
> Renamed from `TTG.Messaging.*` at 8.0.0 (ADR 0008). The old ids stay at 6.0.2203.306 and receive no new versions.

## 1. Overview and package map

| Package | Kind |
|---|---|
| `TabTabGo.Messaging` | domain: models, enums, `MessageException`, ports. The only package that references `TabTabGo.Core` |
| `TabTabGo.Messaging.Email` | email port, base client, `EmailConfiguration` |
| `TabTabGo.Messaging.Email.Smtp` | SMTP (System.Net.Mail on v8, MailKit from v10) |
| `TabTabGo.Messaging.Email.Imap` | IMAP, read-only (MailKit) |
| `TabTabGo.Messaging.Email.SendGrid` | SendGrid |
| `TabTabGo.Messaging.Text` | text port, base client |
| `TabTabGo.Messaging.Text.Twilio` | Twilio SMS and WhatsApp |
| `TabTabGo.Messaging.Text.SmartSmsGateway` | SmartSmsGateway HTTP |
| `TabTabGo.Messaging.Notification` | push port, `NotificationManager` |
| `TabTabGo.Messaging.Notification.Expo` | Expo push |
| `TabTabGo.Messaging.Queue` | queue port, `QueueException` |
| `TabTabGo.Messaging.Queue.AzureStorage` | Azure Storage Queues |

## 2. Release lines

| Line | Branch | TFM | `TabTabGo.Core` | Version |
|---|---|---|---|---|
| v8 | `releases/v8.0.x/v8.0.0` | net8.0 | `[8.1.0, 9.0.0)` | 8.0.0, then 8.0.1, 8.0.2, 8.0.3 |
| v10 | `releases/v10.0.x/v10.0.0` | net10.0 | `[10.0.0, 11.0.0)` | 10.0.0, 10.0.1 |
| v11 | `releases/v11.0.x/v11.0.0` | net11.0 | `[11.0.0, 12.0.0)` | 11.0.0, 11.0.1 |

**Upgrading from 8.0.2.** 8.0.3 requires `TabTabGo.Core` 8.1.0 or later (was 8.0.1), a Core security release that refuses some PATCH
requests 8.0.x accepted; read the `TabTabGo.Core` 8.1.0 release notes before upgrading. The API and behaviour of Messaging do not
change. If your application references `TabTabGo.Core` directly, raise it to 8.1.0 or later as well; otherwise restore stops with
NU1605 (package downgrade).

.NET 8 support ends 2026-11-10. A Messaging line is tagged only after its `TabTabGo.Core` line is on nuget.org.
Techio EPMi stays on `TTG.Messaging` 6.0.2203.306 until its own move to `TabTabGo.Core` 8 or later.

## 3. Upgrading from `TTG.Messaging` 6.x to `TabTabGo.Messaging` 8.0.0

Prerequisites: net8.0 or later, and `TabTabGo.Core` 8.1.0 or later (the 8.0.1-alpha-01, 8.0.1 and 6.x versions conflict: NU1605).

**Pre-migration checklist** (the script lists and, under `--apply`, fixes the package ones; every item otherwise
fails restore with NU1605 or compile with CS0234):

1. Every `TabTabGo.Core` reference in the repo moves from `8.0.1-alpha-01` to `8.1.0`. The companions
   `TabTabGo.Core.Services`, `TabTabGo.Data.EF`, `TabTabGo.Core.Api` and `TabTabGo.Core.Country` are also
   `8.0.1-alpha-01` until their stable versions exist; 8.0.1 is the first stable version of Messaging 8 (8.0.0 is tagged but not
   published): they move together with Core (`--companions-to <version>`).
2. Direct pins at or above the floor Messaging 8 and Core 8.1.0 need: `Newtonsoft.Json` 13.0.4,
   `Azure.Storage.Queues` 12.25.0 (the pin of `Azure.Storage.Queues` below that fails against
   `TabTabGo.Messaging.Queue.AzureStorage`), `Microsoft.AspNetCore.JsonPatch` 8.0.34,
   `Microsoft.Extensions.Logging.Abstractions` 8.0.3 and `Microsoft.Extensions.Options` 8.0.2.
3. B8-2: code that used `TTG.Core` / `TTG.Core.Data` namespaces only because Messaging brought the package in needs a
   direct `TTG.Core` / `TTG.Core.Data` 6.0.2204.122 reference in its own project (the script lists the projects and
   files).
4. A project whose graph references `TabTabGo.Core` 6.x cannot take Messaging 8 (Techio, Q11): the script reports it
   as BLOCKED and `--apply` refuses without `--force`.
5. Logger categories and configuration keys that mention `TTG.Messaging` (`appsettings*.json`, nlog) are reported for
   manual edit; string literals in code are never edited.

Run the migration script on a branch of the consumer (dry run is the default):

```
python3 tabtabgo/scripts/migrate-messaging-namespaces.py <consumer-repo-path>          # shows the diff
python3 tabtabgo/scripts/migrate-messaging-namespaces.py <consumer-repo-path> --apply --new-version 8.0.1  # writes it
```

**Package ids and namespaces**

| 6.x | 8.0.0 |
|---|---|
| `TTG.Messaging` | `TabTabGo.Messaging` |
| `TTG.Messaging.Email` | `TabTabGo.Messaging.Email` |
| `TTG.Messaging.Email.SMTP` | `TabTabGo.Messaging.Email.Smtp` |
| `TTG.Messaging.Email.IMAP` | `TabTabGo.Messaging.Email.Imap` |
| `TTG.Messaging.Email.SendGrid` | `TabTabGo.Messaging.Email.SendGrid` |
| `TTG.Messaging.Text` | `TabTabGo.Messaging.Text` |
| `TTG.Messaging.Text.Twilio` | `TabTabGo.Messaging.Text.Twilio` |
| `TTG.Messaging.Text.SmartSmsGateway` | `TabTabGo.Messaging.Text.SmartSmsGateway` |
| `TTG.Messaging.Notification` | `TabTabGo.Messaging.Notification` |
| `TTG.Messaging.Notification.Expo` | `TabTabGo.Messaging.Notification.Expo` |
| `TTG.Messaging.Notification.FCM` | removed (empty package) |
| `TTG.Messaging.Queue` | `TabTabGo.Messaging.Queue` |
| `TTG.Messaging.Queue.AzureStorage` | `TabTabGo.Messaging.Queue.AzureStorage` |

**Types**

| 6.x | 8.0.0 |
|---|---|
| `SMTPEmailMessagingClient` | `SmtpEmailMessagingClient` |
| IMAP `EmailMessagingClient` / `EmailMessage` / `Attachment` | `ImapEmailMessagingClient` / `ImapEmailMessage` / `ImapAttachment` |
| SendGrid `EmailMessagingClient` | `SendGridEmailMessagingClient` |
| Twilio `SmsMessagingClient` / `WhatsAppMessagingClient` | `TwilioSmsMessagingClient` / `TwilioWhatsAppMessagingClient` |
| SmartSmsGateway `SmsMessagingClient` / `Configuration` | `SmartSmsGatewayMessagingClient` / `SmartSmsGatewayConfiguration` |
| Expo `NotificationService` | `ExpoNotificationProvider` |
| `Notification.Configuration` (placeholder) | removed |

Interfaces, base classes, models, enums and the other configuration classes keep their names. The configuration
section shapes in `appsettings` do not change.

**Behaviour changes in 8.0.0 (B8-x)**

| Id | Change |
|---|---|
| B8-0 | ids, namespaces and 8 type names renamed (above) |
| B8-1 | net8.0 only |
| B8-2 | legacy `TTG.Core` / `TTG.Core.Data` 6, Identity.Stores, NLog and StaticFiles 2.2 no longer arrive transitively; `TabTabGo.Core` >= 8.0.1 < 9 does. Add direct references if your code used the old namespaces (VPortal has 8 such files) |
| B8-3 | `AzureStorageQueueManager.AddToQueue` throws `QueueException` (was `TTG.Core.TTGException`). Its `InnerException` is a **redacted copy** (`SanitizedInnerException`: the original type name inside the message, the original stack frames kept), so code such as `ex.InnerException is RequestFailedException` no longer matches |
| B8-4 | `MessageException` derives from Core's `ApiException` (status 500, `Code` = `ErrorCode`). Core renders `Message` to API clients whatever the status, so `Message` is now a **generic, client-safe text chosen from the error code**; the text you pass (provider error text, status lines) is kept redacted (email addresses and digit runs of four or more digits (phone numbers, OTPs) replaced, 200 characters) in the new `Detail` property and in `ToString()` for server-side logs, and is never serialised. Code that read provider text from `ex.Message` must read `ex.Detail` or the inner exception |
| B8-5 | the FCM package and `Notification.Configuration` are gone |
| B8-6 | SMTP attachment content types come from MimeKit's table |
| B8-10 | SmartSmsGateway sends from the `from` argument (the first sender's phone number in `SendMessage`), with `SenderId` as the fallback, so set `Senders` only to a gateway-registered sender id (or leave it empty). A top-level `OK` with every recipient answer failed throws `MessageException` `MESSAGING_TEXT_SSG_SEND_ERROR`; a partial success returns `Properties["failed"]`. SMTP and SendGrid failed results, `OnError` callbacks and `SendCompleted` results carry a `MessageException` (`SEND_MESSAGE_EMAIL_FAILED`, generic `Message`, provider text redacted in `Detail`) or a redacted copy instead of the raw `SmtpException` / `Exception`: read `result.Exception` as `MessageException.Detail` and stop testing `result.Exception is SmtpException`. The Azure queue log line names the queue only, never the payload |

`InnerException` of any `MessageException` is a redacted copy of the provider exception (type name inside the message, stack frames kept), never the raw provider exception; the same applies to B8-4 below.

A compatibility shim is deliberately not shipped (ADR 0008): the namespaces changed, so type forwarding cannot work.

### 8.0.1 fixes (new ids only)

MSG-11 (failed email send reported as success), MSG-12 (null cc/bcc), MSG-27 (SendGrid client per email), MSG-31 (Expo:
two devices of one user crashed the result map), MSG-32 (IMAP accepted every certificate), MSG-43 (text `SendMessage`
without a message service), MSG-53 (notification manager never sent), MSG-55 (`Broadcast` with `saveMessage: false` returned
true when every push failed), MSG-60 (Expo custom data crash), MSG-61 (Expo results paired with the wrong users after
sorting; a failed batch shifted later results). Each has a named test in `TabTabGo.Messaging.Tests`.

Notes for 8.0.1 callers:

- `INotificationMessaging.Broadcast(string body, string title, ...)` is now `[Obsolete]`: it builds a message with no
  recipients, so it always throws `MESSAGING_NO_RECIPIENTS`. Use `Notify(...)` with recipients or
  `Broadcast(NotificationMessage, ...)`. The compiler warning (CS0618) is a deliberate patch-level warning, not a break.
- `SendGridEmailMessagingClient` keeps its 8.0.0 three-argument constructor (same binary signature; the message service
  is now required in source) and gains a four-argument one (`ILogger`, `IOptions`, `IMessageService = null`,
  `IHttpClientFactory = null`). A two-argument call binds to the four-argument constructor, a three-argument call to the
  three-argument one, and Microsoft DI picks the four-argument one, so a registered factory is used with or without a
  message service. Register
  `services.AddHttpClient("TabTabGo.Messaging.SendGrid")` to control the `HttpClient`; without a factory a shared client
  with a 2-minute connection lifetime is used. The package now references `Microsoft.Extensions.Http`.
- The email failure code stays `SEND_MESSAGE_EMAIL_FAILED` (renamed on v10).
- **Inherited 6.x behaviour, not changed in 8.0.1.** The `IEnumerable<string>` `SendEmail` overload without a `from` drops
  `FromEmailDisplay` (the sender is the bare `FromEmail`). The WhatsApp client always prepends `whatsapp:` to the sender and
  the recipients; an already prefixed number gets a second prefix (the prefix normalising of R92 d is v10 / v11 only).
- **IMAP fails closed.** `ImapEmailMessagingClient` now validates the server certificate with the system trust store and
  rejects an invalid one. Dev servers with a self-signed certificate set `EmailConfiguration.AllowInvalidCertificates = true`
  (a warning is logged each time it is used).
- **Expo result keys and errors.** `ExpoNotificationProvider.PushNotification` still returns
  `IDictionary<MobileParticipant, MessageResult>`, but the dictionary now compares keys by reference (two devices of one user
  are two entries), returns exactly one result per message, never throws for a request-level error body, an unreadable
  gateway page or a transport failure (those become failed results carrying a redacted `MessageException`);
  results follow the order of the messages sent.
- **SmartSmsGateway answers.** Every answer is read: one id per answered recipient, and a `null` or otherwise non-object
  entry is not an id. Such an entry counts as a failed answer (`Properties["failed"]`), so a partly delivered send stays a
  success and an all-failed one throws `MessageException` (`MESSAGING_TEXT_SSG_SEND_ERROR`). Before, an array entry threw a raw
  `ArgumentException` and a string or number entry a raw `InvalidOperationException`. A `responses` value that is not an
  array (an object or a scalar) is the same `MessageException`; `"responses": null` still means no answers.
- **`NotificationManager.Notify(..., save: false)`** now honours the flag (it was always saved); `Broadcast(NotificationMessage,
  saveMessage: false)` counts failures and throws when every push failed.
- Log privacy and masking (no message body, number, address or subject in logs and exception text; secrets masked) are
  unchanged from 8.0.0: see section 6.
- `BaseEmailMessagingClient.SendMessage` records the `Fail` status once and rethrows with the original stack.

## 4. Upgrading 8.x to 10.x

See the B10 rows of the specification (`tabtabgo/docs/messaging-modernization/spec.md` section 6.4). The v10 line is
not part of this branch.

## 5. Send contract and error codes

v8 keeps the 6.x send behaviour, except B8-10. The single send contract (throw `MessageException` on a provider failure, no
retries) arrives on v10 (ADR 0005). Status codes per error code arrive on v10; on v8 `MessageException` is HTTP 500.

## 6. Logging and redaction

**Log privacy and masking apply from 8.0.0** (R11, R16, R24). `MessageException` runs its text through `MessageRedaction`
(ADR 0005) and keeps the result in `Detail` and `ToString()`; nothing else carries provider text.

- **Logs and exception text carry no message body, number, address or subject.** Twilio failures log Sid, error code and
  recipient count; `MessageException.Detail` is built from Sid, error code and Twilio's message, and the provider code is in
  `MessageException.Code` (`TWILIO_<code>`). The base text client logs only the exception type and code. IMAP debug logs
  carry ids and counts.
- **Secrets in exception text and logs are masked** (`MessageRedaction`). What is masked, and what you will see:
  - Credential names, for `key=value`, `key: value`, `"key":"value"` and `'key'='value'`. A name that **ends in** one of: api key,
    access key (also shared / secret access key), account key, private key, secret / shared / signing / auth / encryption key, token, secret,
    password, passwd, pwd, passphrase, passcode, with any prefix (`client_secret`, `refresh_token`, `clientSecret`, `Client-Secret`, `AccountKey`,
    `SharedAccessKey`, `private_key`, `signing_key`); any name ending in `_key` / `-key` (`master_key`, `Ocp-Apim-Subscription-Key`, `x-functions-key`), a camelCase name
    ending in `Key` (`SubscriptionKey`), and `_signature` / `-signature` with an optional number (`X-Amz-Signature`, `X-Hub-Signature-256`); plus
    `sig`, `signature`, `pass` and `key` as whole names and `<x>_sig` / `<x>-sig`. A name that only starts with a word (`tokenizer`,
    `token_count`, `password_hash`, `secretary`) or merely contains `sig` (`design`), `key` (`monkey`, `keyboard`) or `pass` (`bypass`) is not a credential.
  - **A `<credential name>: <word>` phrase is masked even when the word is not a secret.** Ordinary prose such as
    `signature: valid` or `Invalid token: expired` appears as `signature: [secret]` / `Invalid token: [secret]` in
    `MessageException.Detail` and `ToString()`. This is intended (when in doubt, mask more); do not parse those texts.
  - An unquoted value is masked up to the next white space; a quoted value (with escaped quotes) is masked inside its quotes;
    **an unterminated quote is masked to the end of the line**. JSON keeps its shape (`"password":"[secret]"`), also when the
    JSON was serialised into a string (`{\"password\":\"[secret]\"}`).
  - `Authorization: Basic <anything>` is always masked; a bare `Basic <token>` only when the token looks like base64 (so
    `Basic auth is not configured` is left alone). `Bearer <token>`, `Bearer: <token>` and `Bearer=<token>` are masked, up to
    the next white space, comma, semicolon or quote.
  - A JSON key written with `\uXXXX` escapes (`"t\u006fken"`, also escaped twice, `\\u006f`) is decoded before the name is checked.
    Because digit runs are replaced too, a four-digit escape in a key is rewritten (`"\u0074oken"` appears as `"\u[number]oken"`);
    the value is still masked.
  - `Authorization:` with any scheme masks the rest of its line (the scheme word is kept for a single-token scheme); `Authorization` and `Proxy-Authorization` are
    masked as JSON keys, as XML elements (also across lines) and as `name="Authorization"` attribute pairs; a scheme alone at the end of a line masks the next line
    (see the residual block).
  - XML credential elements, attribute pairs (`<add key="ApiKey" value="x"/>`, both orders) and setting children are masked.
  - Expo push tokens (`ExponentPushToken[redacted]`) and SendGrid keys (`SG.x.y`) are masked.
  - E-mail addresses and any run of four or more digits (phone numbers, one-time codes, ids) are replaced, and the text is cut
    to 200 characters.

**Residual risk: the filter is best effort, not a guarantee, and it is not complete** (R39, R40). `MessageRedaction` is a
pattern-based filter for provider error text. It masks the shapes listed above and nothing else:

- **Residual statement (owner summary; the release notes of 8.0.1, 10.0.0 and 11.0.0 carry it).** The log filter masks credentials by their names and by well-known shapes
  (Bearer / Basic / `Authorization` headers, SendGrid keys, Expo push tokens, XML elements and attribute pairs, JSON at any depth of escaping). It is best effort, not a
  guarantee. It does not recognise: secrets under names it does not know (`credential`, `auth`, `session`, cookies) or with no name at all (a bare password in prose, the quoted
  password of an IMAP `LOGIN` line); a short, letters-only, single-case word after a common English word in an `Authorization` header; the second and later elements of a JSON
  array under a credential key; a quoted Bearer token (`Bearer "abc"`) or one written in angle brackets (`Bearer <abc>`); an XML attribute pair whose quoting is broken so that
  a quote swallows the key attribute or the next credential on the line; and a credential field that follows an `Authorization` header value, or the bare word `Bearer`, on the
  same line: an XML element whose start tag is on that line and whose value is on the next line, or a `name: value` pair (`Bearer client_secret: x`). It over-masks by design:
  every run of four or more digits, the content of any `<key>` element, ids whose names end in `key`, and the line after a line that ends in an authorization scheme word. The
  text is also cut to 200 characters.
- Further residuals (verified, low likelihood, to be fixed in a patch): a non-space Unicode space (NBSP, FF, VT, U+2003, U+3000) between `Bearer` / `Basic` and the token; a lone
  carriage return, U+2028, U+2029 or NEL as the line break after a scheme (LF and CRLF are handled); a next-line token padded with a single `=` followed by more text on that line
  (`Authorization: ApiKey` newline `Zm9v...MA= trailing`); a processing instruction between an element start tag and its text.
- Patch list (deferred, the filter is frozen): `MessageRedaction.Redact` handles a regex timeout only; a broader `catch (Exception) { return "[redacted]"; }` hardening is deferred to the next patch.
- An `Authorization:` header value runs to the end of its line: it swallows the start tag of a credential element that begins later on that line, so the value of that element,
  when it is on the NEXT line, is not masked (`Authorization: ApiKey, <setting name="Password">` newline `<value>x</value>`: the value stays).

- It does **not** recognise secrets under other names (`credential`, `auth`, `session`, cookies); `X-Amz-Signature` is masked, and `key` and `pass` are masked as whole names only, never as the end of another word (`monkey`, `bypass`), or a
  bare secret in prose with no name or prefix.
- JSON is masked when it is plain or serialised into a string at any depth (a quote preceded by any run of backslashes; tested at 1 to 1,023 backslashes, with
  unequal runs, unicode-escaped keys and secrets that contain escaped quotes).
- After a credential key whose value is an array (`"token":["a","b"]`), only the first element is masked; later elements can
  survive.
- A quoted Bearer token (`Bearer "abc"`) is not masked; an unquoted one is.
- A key that contains a space (`"my password"`) is not recognised as a credential name, and a `\/` escape inside a key or value
  is not decoded.
- A pair that follows a malformed value of a credential key (a missing closing quote), or a string value that ends in a quoted credential name and a colon
  (`"invalid 'token': "`), may not be masked; in plain JSON an unterminated value can also hide a pair at the start of the next line.
- It does not detect message bodies; they are only shortened (200 characters). A regex timeout replaces the whole text with
  `[redacted]`. The timeout is a 1 s backstop per expression, not a budget: the input is capped at 4,000 characters and every expression and scanner is bounded by that cap
  (worst warm 4,000-character probe: 2.6-3.3 ms; a cold first full call, which JIT-compiles every expression, up to about 190 ms; the static constructor of the
  filter runs every expression once over a sample, so that cost is paid outside any deadline). A 200 ms deadline made the result depend on machine load
  (observed load averages of 300-490).
- XML: a credential element is masked when its content is text, an entity-encoded value or a CDATA section (to the first `]]>`, or to the end of
  the input when it is never closed; `<Password><![CDATA[x]]></Password>` and `<ApiKey> <![CDATA[x]]></ApiKey>` are masked). Not recognised: an element or key
  name that is itself escaped (`&lt;Password&gt;x&lt;/Password&gt;`, `&#x70;assword=x`), a credential element whose content is a child element or an XML
  comment (`<Password><Value>x</Value></Password>`), and a secret that contains `]]>` (an XML writer splits it into two CDATA sections; the part after the
  first one is not masked).
- URL-encoding is decoded only for the key separator (`password%3Dx`, `token%3Ax`), an encoded `&` before a key name (`...%26sig%3Dx`) and the e-mail `@` (`%40`);
  other encoded names or values are not.
- Addresses: IPv4 dotted quads are masked; IPv6 addresses and decimal or hexadecimal IPv4 spellings are not (hex groups that hold four digits in a row are
  masked as numbers by accident, not by rule). An `Authorization:` header masks the rest of its line; a credential on the next line is covered by the next-line rule below.
- Next-line credentials (round 7, fail closed): when a scheme is the LAST thing on its line (`Bearer` and `Basic` anywhere; any other single-token scheme such as `Token`, `ApiKey`, `Bot`,
  `NTLM` on a line that mentions `Authorization`; optional spaces or tabs and an optional `:` or `=` before the line break, LF or CRLF), the NEXT line is taken to be the credential and is masked
  WHOLE, from its first non-blank character to the end of the line, or to the first `<` that starts a tag (the line break, the leading blanks and the markup stay). A chain of such lines masks each line after it. A next line is left to the other
  rules, not consumed, only when it clearly starts a field: it is blank, or begins with `<` or `{`, or with a quoted JSON key (`"name":`, `\"name\"=`), or with `[` followed by `[`, `{`, a quote,
  `]` or white space, or is a `name=value` or `name: value` pair (a name of letters, digits and `- _ .`; for `:` a space and a value must follow). Accepted residuals: a secret that itself has the
  shape `name=value` or `SECRET: x` (a bare token followed by a colon and a space) counts as a field start; a secret that begins with `<` or `{`, or that follows a blank line, is a line of its own, and what follows a `<` and a letter inside a secret stays;
  and the plain word `Bearer` or `Basic` at the end of a line in prose masks the line after it, and so do `Token`, `Key`, `App`, `Bot`, `AWS`, `JWT` and the other single-token schemes on a line that mentions `Authorization` (`Authorization failed: invalid API Key` newline masks the next line); this over-masking is by design. The element `<Authorization>` / `<Proxy-Authorization>` is masked across lines to
  its closing tag, or to the end of the input when there is none. In plain JSON an `Authorization` value ends at the first unescaped quote; when more text is glued after that quote, it is masked up to the
  next separator.
- Names added in round 3: any name ending in `_key` / `-key` (`master_key`, `subscription_key`, `Ocp-Apim-Subscription-Key`, `x-functions-key`), a camelCase name
  ending in `Key` (`SubscriptionKey`; `monkey`, `turkey`, `keyboard` are kept), `_signature` / `-signature` with an optional number (`X-Amz-Signature`,
  `oauth_signature`, `X-Hub-Signature-256`). Namespaced XML elements (`<wsse:Password>`, `<ns:ApiKey>`) are masked. In attribute-style pairs
  (`<add key="ApiKey" value="x"/>`, `<param name="password" value="x"/>`) the `value` attribute is masked, in either attribute order, when the `key` or
  `name` attribute holds a credential name. Tokens cut in half by the 4,000-character input cap (Expo token, `SG.` key) are masked as far as they go.
- `Authorization:` masks the credentials of the scheme (`Token`, `Negotiate`, `NTLM`, `ApiKey`: the token; `Digest`, `AWS4-HMAC-SHA256`, `OAuth`, `Hawk`:
  the rest of the line) and, for any other value (an unknown scheme, or prose), the first token and the token right after it, unless that second token is, whole, one of a short list of
  common English words (`required`, `header`, `missing`, `invalid`, ...): then only the first token is masked and the rest of the sentence survives. Fail closed
  on doubt: `Authorization: Foo requiredxyz` and `Authorization: Foo header;` are masked.
- Attribute pairs are read by a quote-aware scanner (a `>` inside a quoted value, unquoted values and unterminated quotes are handled; an unterminated quote is
  masked to the end of the line). A tag whose quoting is malformed so that a quote swallows the `key` / `name` attribute itself
  (`<add value="abc key="ApiKey"/>`) is not recognised as a credential pair.
- Concatenated lower-case names (`subscriptionkey`, `ocpapimsubscriptionkey`, `masterkey`, `primarykey`, `secondarykey`, `serverkey`, `xfunctionskey`) are masked;
  `passport`, `sigma`, `keystore`, `monkey`, `keyboard` are kept. A `SG.` key that runs to the very end of the input (cut by the 200-character / 4,000-character
  limits) is masked from its first character; `SG.Models.Foo` inside a sentence is kept, at the very end of the text it is masked too.
- .NET `user.config` child values (`<setting name="client_secret"><value>x</value></setting>`, also `add`, `param`, `property`) are masked when the setting
  name is a credential name and the `<value>` element directly follows the start tag.
- Digit runs of four or more digits are masked everywhere, error codes included (`Twilio 21211` appears as `Twilio [number]`): provider error codes travel in
  `MessageResult.ErrorCode` / `MessageException.ErrorCode`, never in the message text.
- A quoted attribute value is read to its closing quote, to the end of the line, or to the next tag, whichever comes first, and an unterminated one is masked up to there
  (fail closed): a value that runs over several lines is masked on its first line only. A JSON key `"Authorization"` with a scheme value is masked like the header.
- `Authorization:` with an unknown scheme masks the first two tokens unless the second is a common English word, and any later opaque-looking token on the line.
- Not recognised: a letters-only word of a single case, shorter than 20 characters, that is the third token or later of an unknown-scheme `Authorization` value whose
  second token is a common English word (`Authorization: Foo invalid mysecretword`, `Authorization: Foo invalid ABCDEFGHIJKLMNOP`, `Authorization: invalid token mysecret`).
- Names with a dotted or colon-separated prefix are masked in JSON keys, escaped JSON keys and XML elements (`"spring.mail.password"`, `"Smtp:Password"`,
  `<Smtp.Password>`), and `passphrase`, `pass_phrase`, `passcode` are credential names. A credential-named element that carries its value as an attribute
  (`<Password value="x"/>`, `<ns:ApiKey ns:value="x"/>`), the pairs `k` / `v` and `id` / `value`, a `Header name="Authorization"`, and the text content of
  `<property name="...password">` and `<entry key="password">` are masked. A comma-separated list of `Authorization` challenges is masked challenge by
  challenge.
- Not recognised (accepted, no code): Unicode curly quotes and the full-width colon as separators, zero-width characters inside a name, `<input type="password" value="x">`
  and `<meta name="csrf-token" content="x">` (the credential word is the value of a `type` / `name` attribute and the secret is in another attribute),
  `subscription_keyValue=x`, `PASSWORD[0]=x`, `[PASSWORD]=x`, backtick-quoted names, `client_secret.value=x`..
- A quoted attribute value that contains `<` (a tag, a CDATA section, a comment) ends there, and the value is masked to the end of the line; text after it on
  the line is masked too. After a comma in an `Authorization` value only the allow-listed header labels below keep their value; all other text after a comma is masked.
- A second `Authorization` / `Proxy-Authorization` header on the same line is read as a header of its own.
- Serialised JSON is read at any depth (a quote preceded by any run of backslashes; the runs before and after a key need not be equal), also for keys written with `\\uXXXX` escapes (any run of backslashes before the `u`; keys of up to 1,024 characters). Sibling `<key>` / `<name>` elements that name a credential, followed by `<value>` / `<string>`,
  are masked, as is the content (text, CDATA sections, comments) of a credential-naming `setting` / `add` / `param` / `property` / `entry` / `header` and of its first
  child element, up to the closing tag of the setting (comments and CDATA sections in front of a child, nested and namespaced children included; a start tag that is never closed is masked to the end of its line); an unclosed comment or CDATA section is masked to the end of the input. `Authorization: Token` with the credential on the next line is masked.
- After a comma in an `Authorization` value, the value after a header label with a fixed shape is kept ONLY when it has that shape: `x-request-id`, `request-id`,
  `x-correlation-id`, `correlation-id`, `trace-id`, `x-amzn-requestid`, `x-ms-request-id` (a canonical UUID or a hex id of at most 16 characters: a longer hex string could be a key), `retry-after` and
  `content-length` (digits; `retry-after` also an HTTP date), `date` (an HTTP or ISO date), `content-type` (a registered top-level type, a subtype of at most 40 characters, optionally `charset` / `q` parameters; a `boundary` is not kept),
  `traceparent` (the W3C form), `cf-ray` (`<16 hex>-<3 letters>`). Any other value after those labels (`x-request-id: SECRETvalue123`), free-text labels (`error`,
  `message`, `status`, `server`, `host`, `user-agent`, `accept`), any other label and any other text after a comma (`retrying in 5s`, `Host: h`) go through the
  normal rules and are masked; every token after a kept value goes through the normal rules too (a scheme keyword starts a new credential; an opaque token is masked: a digit but not only digits, mixed case, a run of 20 or more encoded-looking characters, or a
  `name=value` token with 4 or more characters after the `=`). A letters-only word of one case after the kept value (`x-request-id: 5f3a secretword`) is not recognised. Digit runs in a kept date or ID are
  still masked by the number rule. Authorization in serialised JSON is masked whole (the scheme word is not kept), and a value with a quote or escaped quote
  inside it is masked to the exact closing quote or to the end of the line.
- First-call latency: the static constructor of the filter builds and runs every expression once, which costs 240-800 ms on the first use of the type (paid once per
  process by whichever caller reaches an error path first); every later call costs milliseconds. All expressions are culture-invariant (the result is the same under
  tr-TR, az-Latn-AZ and ar-SA).
- Accepted shapes: a raw `<` or an unescaped quote inside an XML value (invalid XML: the value is masked to the end of the line, text after it with it); `/>` inside
  a quoted attribute inside a setting scan; ordinary text such as `page=12` in the third position of an `Authorization` value is masked (a `name=value` token with
  4 or more characters after the `=` counts as opaque); a 16-character hex string or a UUID is kept in a request-id slot; realistic non-XML error text after a
  comma that follows an `Authorization` value is mostly masked.
- Bare secrets with no name in a transport line are not recognised: IMAP `LOGIN user@example.org "secret"` masks the address and leaves the quoted password. The libraries in
  `src/` never attach a `ProtocolLogger`, and IMAP errors reach `MessageException.Detail` only through the exception text.
- Measured cost of the digit rule: a run of 4 or more digits is replaced by `[number]` whatever the separator, so provider error codes and ids lose their digits (`Twilio error 21608`
  appears as `Twilio error [number]`, `550 5.1.1` as `[number]`, the UUID segment `2b9e1c7d-0003-0021-...` as `2b9e1c7d-[number]...`). Provider error codes travel in
  `MessageResult.ErrorCode` / `MessageException.ErrorCode`, not in the message text.
- **Known over-masking** (inherent to matching on key names; left as it is): the content of any `<key>` element (`<item><key>color</key>...` appears as `<key>[secret]</key>`), diagnostic ids that end in `key` (`PartitionKey=orders RowKey=abc-9`, `Idempotency-Key: 8a1b already used`,
  `duplicate_key: constraint violated`, `foreign_key=fk_orders_users failed`, `Public-Key: pinning failed`, `x-functions-key: please add it`), `Invalid token: DeviceNotRegistered`, `The token: expired at the provider`,
  `Key: not provided`, `pass: invalid recipient`, `<add key="Timeout" value="30"/>` (the `key` attribute value is masked because `key` is a credential name).
- **Not masked beyond the first value token:** `token = abc def` and `password: my secret pass` mask `abc` / `my`, not the words that follow; a passphrase
  with spaces is not covered unless it is quoted.
- **Not covered, no code path here:** MailKit protocol-log lines (`AUTH PLAIN <base64>`, `AUTHENTICATE XOAUTH2 <token>`, IMAP `LOGIN user pass`). The libraries in
  `src/` never attach a `ProtocolLogger`, so these lines are not produced by this package; if a host adds one, its output must not reach logs.
  AWS access key ids (`AKIA...`) have no rule of their own; only the secret key under a credential name is masked.
- It masks more than strictly needed: `<credential name>: <word>` and `Bearer <word>` are masked even in ordinary prose.

Treat `MessageException.Detail` and `ToString()` as internal diagnostics. Never log raw provider payloads, or unsanitised
exceptions from other libraries. Report a leak with the input shape; the shape is added to the shared test corpus on every line.

The v10 line carries the same behaviour (FR-15).

## 7. Testing

Three tiers (ADR 0004):

| Tier | Category | Needs | Command |
|---|---|---|---|
| Unit | none | nothing (no network; a network guard fails any socket use) | `dotnet test --filter "Category!=Integration&Category!=Live"` |
| Integration | `Integration` | Docker (Azurite container); skipped with a message when Docker is absent | `dotnet test --filter "Category=Integration"` |
| Live smoke | `Live` | environment variables; never in CI | not part of the v8 line |
| Coverage gate | unit tier | Python 3; delete `artifacts/test-results` first (a second or stale report is refused) | `dotnet test test/TabTabGo.Messaging.Tests --collect:"XPlat Code Coverage" --results-directory artifacts/test-results/TabTabGo.Messaging.Tests` (the folder names the project), then `python3 scripts/coverage-gate.py artifacts/test-results` (line 85 / branch 75 on the totals; every method, constructor, static constructor, local function and accessor has a unit test; only lambdas and closure classes are exempt) |

## 8. Building and releasing

- The stable dispatch fallback relies on repository rulesets (owner settings): tag protection for `v*`, no branches named `v*`, and a ruleset on
  `releases/**` branches (the dispatch runs from `master` or `releases/v*`, and the guard scripts it trusts come from that ref).

- `global.json` pins the SDK line; `Directory.Build.props` holds the version (`VersionPrefix`) and metadata;
  `Directory.Packages.props` holds all package versions (Central Package Management).
- `TabTabGo.Core` is resolved from the bounded range `[8.1.0, 9.0.0)`. `TabTabGo.Core` 8.1.0 is on nuget.org, so a plain restore uses it. To build against an unreleased Core, use a
  local pack:

  ```
  python3 tabtabgo/scripts/pack-core-local.py --line v8
  dotnet build TabTabGo.Messaging.sln -p:TabTabGoCoreVersion=8.0.1-local.<sha> \
    --source https://api.nuget.org/v3/index.json --source <workspace>/tabtabgo/.local-nuget
  ```

  A package that depends on a `-local` Core is refused by `release.yml`.
- **API gate:** `dotnet pack` runs the SDK's package validation against the previous release of this line (8.0.2,
  `PackageValidationBaselineVersion` in `Directory.Build.props`) in strict mode: a patch release may neither remove nor add public
  API, and a difference fails the pack. Test projects are not packed and take no part.
- **Lock files:** `packages.lock.json` is committed for every project (generated against nuget.org with
  `dotnet restore -p:RestorePackagesWithLockFile=true`, Core 8.1.0). After changing a package version, delete the lock files and
  regenerate them the same way. `release.yml` requires them and
  restores in locked mode with no unlocked fallback; `ci.yml` locks as soon as they exist.
- **Indirect security fixes are direct references:** a vulnerable transitive package is fixed by a direct `PackageReference` with the
  patched version in `Directory.Packages.props` (Twilio -> `Microsoft.Bcl.Memory`, Email.Smtp and Email.Imap ->
  `Microsoft.Bcl.Cryptography`); transitive pinning stays off.
- **Stable publishing fails closed.** The `publish-stable` job runs only when the repository variable
  `STABLE_PUBLISH_MODE` is exactly `environment` (public repository, `nuget-stable` environment with a required
  reviewer). Otherwise the only stable path is the `workflow_dispatch` run of `release.yml` (input `tag`), which must run
  from `refs/heads/master`, as a first attempt by an actor in `RELEASE_APPROVERS`. Recommended owner settings: a tag
  protection ruleset for `v*` and a ruleset that blocks branches named `v*`. Other variables: `NUGET_USER`,
  `USE_TRUSTED_PUBLISHING`. **Owner action:** delete the `NUGET_KEY` secret after the first successful trusted publish.
- `ci.yml` validates pull requests (never publishes, no secrets). `release.yml` runs on a `v*` tag, checks the tag
  against the release branch, the TFM, `VersionPrefix` and `global.json`, builds, tests, packs and inspects the 12
  packages, then publishes (stable releases only, after approval).

## 9. License

MIT. See `LICENSE`.
