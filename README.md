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
| v8 | `releases/v8.0.x/v8.0.0` | net8.0 | `[8.0.1, 9.0.0)` | 8.0.0, then 8.0.1 |
| v10 | `releases/v10.0.x/v10.0.0` | net10.0 | `[10.0.0, 11.0.0)` | 10.0.0-rc.1, 10.0.0 |
| v11 | `releases/v11.0.x/v11.0.0` | net11.0 | `[11.0.0, 12.0.0)` | 11.0.0-rc.N |

.NET 8 support ends 2026-11-10. A Messaging line is tagged only after its `TabTabGo.Core` line is on nuget.org.
Techio EPMi stays on `TTG.Messaging` 6.0.2203.306 until its own move to `TabTabGo.Core` 8 or later.

## 3. Upgrading from `TTG.Messaging` 6.x to `TabTabGo.Messaging` 8.0.0

Prerequisites: net8.0 or later, and `TabTabGo.Core` 8.0.1 (the 8.0.1-alpha-01 and 6.x versions conflict: NU1605).

**Pre-migration checklist** (the script lists and, under `--apply`, fixes the package ones; every item otherwise
fails restore with NU1605 or compile with CS0234):

1. Every `TabTabGo.Core` reference in the repo moves from `8.0.1-alpha-01` to `8.0.1`. The companions
   `TabTabGo.Core.Services`, `TabTabGo.Data.EF`, `TabTabGo.Core.Api` and `TabTabGo.Core.Country` are also
   `8.0.1-alpha-01`, and **no stable 8.0.1 exists for them on nuget.org yet** (checked 2026-11-04): they move together
   with Core once published (`--companions-to <version>`).
2. Direct pins at or above the floor Messaging 8 and Core 8.0.1 need: `Newtonsoft.Json` 13.0.4,
   `Azure.Storage.Queues` 12.25.0 (the pin of `Azure.Storage.Queues` below that fails against
   `TabTabGo.Messaging.Queue.AzureStorage`), `Microsoft.AspNetCore.JsonPatch` 8.0.33,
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
- **IMAP fails closed.** `ImapEmailMessagingClient` now validates the server certificate with the system trust store and
  rejects an invalid one. Dev servers with a self-signed certificate set `EmailConfiguration.AllowInvalidCertificates = true`
  (a warning is logged each time it is used).
- **Expo result keys and errors.** `ExpoNotificationProvider.PushNotification` still returns
  `IDictionary<MobileParticipant, MessageResult>`, but the dictionary now compares keys by reference (two devices of one user
  are two entries), returns exactly one result per message, never throws for a request-level error body, an unreadable
  gateway page or a transport failure (those become failed results carrying a redacted `MessageException`);
  results follow the order of the messages sent.
- **`NotificationManager.Notify(..., save: false)`** now honours the flag (it was always saved); `Broadcast(NotificationMessage,
  saveMessage: false)` counts failures and throws when every push failed.
- Log privacy and masking (no message body, number, address or subject in logs and exception text; secrets masked) are
  unchanged from 8.0.0: see section 6.
- `BaseEmailMessagingClient.SendMessage` records the `Fail` status once and rethrows with the original stack.

## 4. Upgrading 8.x to 10.x

See the B10 rows of the specification (`tabtabgo/docs/messaging-modernization/spec.md` section 6.4). The v10 line is
not part of this branch.

## 5. Send contract and error codes

v8 keeps the 6.x send behaviour. The single send contract (throw `MessageException` on a provider failure, no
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
    access key (also shared / secret access key), account key, private key, token, secret, password, passwd, pwd, with any prefix
    (`client_secret`, `refresh_token`, `clientSecret`, `Client-Secret`, `AccountKey`, `SharedAccessKey`, `private_key`); plus
    `sig` and `signature` as whole names and `<x>_sig` / `<x>-sig`. A name that only starts with a word (`tokenizer`,
    `token_count`, `password_hash`, `secretary`) or merely contains `sig` (`design`) is not a credential.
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
  - Expo push tokens (`ExponentPushToken[redacted]`) and SendGrid keys (`SG.x.y`) are masked.
  - E-mail addresses and any run of four or more digits (phone numbers, one-time codes, ids) are replaced, and the text is cut
    to 200 characters.

**Residual risk: the filter is best effort, not a guarantee, and it is not complete** (R39, R40). `MessageRedaction` is a
pattern-based filter for provider error text. It masks the shapes listed above and nothing else:

- It does **not** recognise secrets under other names (`credential`, `auth`, `key`, `session`, cookies, `X-Amz-Signature`), or a
  bare secret in prose with no name or prefix.
- JSON is masked when it is plain or serialised **once** into a string. It is not masked when it is embedded two or more levels
  deep (JSON in a string in a string).
- After a credential key whose value is an array (`"token":["a","b"]`), only the first element is masked; later elements can
  survive.
- A quoted Bearer token (`Bearer "abc"`) is not masked; an unquoted one is.
- A key that contains a space (`"my password"`) is not recognised as a credential name, and a `\/` escape inside a key or value
  is not decoded.
- A pair that follows a malformed value of a credential key (a missing closing quote), or a string value that ends in a quoted credential name and a colon
  (`"invalid 'token': "`), may not be masked; in plain JSON an unterminated value can also hide a pair at the start of the next line.
- It does not detect message bodies; they are only shortened (200 characters). A regex timeout replaces the whole text with
  `[redacted]`.
- XML: a credential element is masked when its content is text, an entity-encoded value or a CDATA section (to the first `]]>`, or to the end of
  the input when it is never closed; `<Password><![CDATA[x]]></Password>` and `<ApiKey> <![CDATA[x]]></ApiKey>` are masked). Not recognised: an element or key
  name that is itself escaped (`&lt;Password&gt;x&lt;/Password&gt;`, `&#x70;assword=x`), a credential element whose content is a child element or an XML
  comment (`<Password><Value>x</Value></Password>`), and a secret that contains `]]>` (an XML writer splits it into two CDATA sections; the part after the
  first one is not masked).
- URL-encoding is decoded only for the key separator (`password%3Dx`, `token%3Ax`), an encoded `&` before a key name (`...%26sig%3Dx`) and the e-mail `@` (`%40`);
  other encoded names or values are not.
- Addresses: IPv4 dotted quads are masked; IPv6 addresses and decimal or hexadecimal IPv4 spellings are not (hex groups that hold four digits in a row are
  masked as numbers by accident, not by rule). An `Authorization:` header masks the rest of its line; a header folded onto the next line is not covered.
- Names added in round 3: any name ending in `_key` / `-key` (`master_key`, `subscription_key`, `Ocp-Apim-Subscription-Key`, `x-functions-key`), a camelCase name
  ending in `Key` (`SubscriptionKey`; `monkey`, `turkey`, `keyboard` are kept), `_signature` / `-signature` with an optional number (`X-Amz-Signature`,
  `oauth_signature`, `X-Hub-Signature-256`). Namespaced XML elements (`<wsse:Password>`, `<ns:ApiKey>`) are masked. In attribute-style pairs
  (`<add key="ApiKey" value="x"/>`, `<param name="password" value="x"/>`) the `value` attribute is masked, in either attribute order, when the `key` or
  `name` attribute holds a credential name. Tokens cut in half by the 4,000-character input cap (Expo token, `SG.` key) are masked as far as they go.
- `Authorization:` masks the credentials of the scheme (`Token`, `Negotiate`, `NTLM`, `ApiKey`: the token; `Digest`, `AWS4-HMAC-SHA256`, `OAuth`, `Hawk`:
  the rest of the line) and, for any other value (an unknown scheme, or prose), the first token and the token right after it, unless that second token is, whole, one of a short list of
  common English words (`required`, `header`, `missing`, `invalid`, ...): then only the first token is masked and the rest of the sentence survives. Fail closed
  on doubt: `Authorization: Foo requiredxyz` and `Authorization: Foo header;` are masked. A credential that is the third token or later of an unknown-scheme
  value is not covered (`Authorization: Foo Bar secret123`).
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
- `Authorization:` with an unknown scheme masks the first two tokens unless the second is a common English word, and any later opaque-looking token on the line; a
  credential that is a plain lower-case word after a prose word is not recognised.
- Names with a dotted or colon-separated prefix are masked in JSON keys, escaped JSON keys and XML elements (`"spring.mail.password"`, `"Smtp:Password"`,
  `<Smtp.Password>`), and `passphrase`, `pass_phrase`, `passcode` are credential names. A credential-named element that carries its value as an attribute
  (`<Password value="x"/>`, `<ns:ApiKey ns:value="x"/>`), the pairs `k` / `v` and `id` / `value`, a `Header name="Authorization"`, and the text content of
  `<property name="...password">` and `<entry key="password">` are masked. A comma-separated list of `Authorization` challenges is masked challenge by
  challenge.
- **Known over-masking** (inherent to matching on key names; left as it is): diagnostic ids that end in `key` (`PartitionKey=orders RowKey=abc-9`, `Idempotency-Key: 8a1b already used`,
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

## 8. Building and releasing

- The stable dispatch fallback relies on repository rulesets (owner settings): tag protection for `v*`, no branches named `v*`, and a ruleset on
  `releases/**` branches (the dispatch runs from `master` or `releases/v*`, and the guard scripts it trusts come from that ref).

- `global.json` pins the SDK line; `Directory.Build.props` holds the version (`VersionPrefix`) and metadata;
  `Directory.Packages.props` holds all package versions (Central Package Management).
- `TabTabGo.Core` is resolved from the bounded range `[8.0.1, 9.0.0)`. Until Core 8.0.1 is on nuget.org, build against a
  local pack:

  ```
  python3 tabtabgo/scripts/pack-core-local.py --line v8
  dotnet build TabTabGo.Messaging.sln -p:TabTabGoCoreVersion=8.0.1-local.<sha> \
    --source https://api.nuget.org/v3/index.json --source <workspace>/tabtabgo/.local-nuget
  ```

  A package that depends on a `-local` Core is refused by `release.yml`.
- **Pre-tag condition for v8.0.0:** after `TabTabGo.Core` 8.0.1 is on nuget.org, generate and commit
  `packages.lock.json` for every project with `dotnet restore -p:RestorePackagesWithLockFile=true` (a plain restore never
  creates the first lock file, because the lock file is only used once it exists). `release.yml` requires them and
  restores in locked mode with no unlocked fallback; `ci.yml` locks as soon as they exist.
- **Stable publishing fails closed.** The `publish-stable` job runs only when the repository variable
  `STABLE_PUBLISH_MODE` is exactly `environment` (public repository, `nuget-stable` environment with a required
  reviewer). Otherwise the only stable path is the `workflow_dispatch` run of `release.yml` (input `tag`), which must run
  from `refs/heads/master`, as a first attempt by an actor in `RELEASE_APPROVERS`. Recommended owner settings: a tag
  protection ruleset for `v*` and a ruleset that blocks branches named `v*`. Other variables: `NUGET_USER`,
  `USE_TRUSTED_PUBLISHING`. **Owner action:** delete the `NUGET_KEY` secret after the first successful trusted publish.
- `ci.yml` validates pull requests (never publishes, no secrets). `release.yml` runs on a `v*` tag, checks the tag
  against the release branch, the TFM, `VersionPrefix` and `global.json`, builds, tests, packs and inspects the 12
  packages, then publishes (pre-releases automatically, stable releases after approval).

## 9. License

MIT. See `LICENSE`.
