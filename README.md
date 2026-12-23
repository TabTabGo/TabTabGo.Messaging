# TabTabGo.Messaging

Port-and-adapter packages for outbound and inbound messaging: email (SMTP, IMAP, SendGrid), text (Twilio SMS and
WhatsApp, SmartSmsGateway), push (Expo) and queues (Azure Storage). Used by Lisa 2, VPortal and Techio EPMi.

> This is the **v11 line** (`net11.0`, `TabTabGo.Core` 11, version `11.0.0`). The v10 line (`net10.0`, Core 10) and 8.0.1 (`net8.0`, Core 8.0.1) carry the
> same behaviour for applications that are not on .NET 11 (8.0.0 must not be used: the notification manager never sends, text
> `SendMessage` throws without a message service and IMAP accepts any certificate). The behaviour differences between 8.0.1 and the v10 / v11
> lines are the **B10 table** in section 4 ("Upgrading 8.x to 10.x", below); read it before moving a consumer.
>
> Renamed from `TTG.Messaging.*` at 8.0.0 (ADR 0008). The old ids stay at 6.0.2203.306 and receive no new versions.

## 1. Overview and package map

| Package | Kind |
|---|---|
| `TabTabGo.Messaging` | domain: models, enums, `MessageException`, ports. The only package that references `TabTabGo.Core` |
| `TabTabGo.Messaging.Email` | email port, base client, `EmailConfiguration` |
| `TabTabGo.Messaging.Email.Smtp` | SMTP over MailKit (System.Net.Mail on v8) |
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
| v8 | `releases/v8.0.x/v8.0.0` | net8.0 | `[8.0.1, 9.0.0)` | 8.0.0, then 8.0.1, 8.0.2 |
| v10 | `releases/v10.0.x/v10.0.0` | net10.0 | `[10.0.0, 11.0.0)` | 10.0.0, 10.0.1 |
| v11 (this) | `releases/v11.0.x/v11.0.0` | net11.0 | `[11.0.1, 12.0.0)` | 11.0.0, 11.0.1, 11.0.2 |

**Upgrading from 11.0.1.** 11.0.2 requires `TabTabGo.Core` 11.0.1 or later (was 11.0.0), which contains security fixes; read the
`TabTabGo.Core` 11.0.1 release notes. The API and behaviour of Messaging do not change. If your application references `TabTabGo.Core`
directly, raise it to 11.0.1 or later as well; otherwise restore stops with NU1605 (package downgrade).

.NET 8 support ends 2026-11-10. A Messaging line is tagged only after its `TabTabGo.Core` line is on nuget.org.
Techio EPMi stays on `TTG.Messaging` 6.0.2203.306 until its own move to `TabTabGo.Core` 8 or later.

## 3. Upgrading from `TTG.Messaging` 6.x to `TabTabGo.Messaging` 8.0.0

Prerequisites: net8.0 or later, and `TabTabGo.Core` 8.0.1 (the 8.0.1-alpha-01 and 6.x versions conflict: NU1605).

**Pre-migration checklist** (the script lists and, under `--apply`, fixes the package ones; every item otherwise
fails restore with NU1605 or compile with CS0234):

1. Every `TabTabGo.Core` reference in the repo moves from `8.0.1-alpha-01` to `8.0.1`. The companions
   `TabTabGo.Core.Services`, `TabTabGo.Data.EF`, `TabTabGo.Core.Api` and `TabTabGo.Core.Country` are also
   `8.0.1-alpha-01` until their stable versions exist; 8.0.1 is the first stable version of Messaging 8 (8.0.0 is tagged but not
   published): they move together with Core (`--companions-to <version>`).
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

`InnerException` of any `MessageException` is a redacted copy of the provider exception (type name inside the message, stack frames kept), never the raw provider exception; the same applies to B8-4 above.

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
  (a warning is logged each time it is used). On 10 / 11 the same option also governs SMTP (MailKit validation off, a warning on each send); on 8.0.1 it governs IMAP only.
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

## 4. Upgrading 10.x to 11.x, and 8.x to 10.x

**10.0.0 to 11.0.0:** the target framework (net11.0), Microsoft.Extensions.* 11.0.0 and `TabTabGo.Core` `[11.0.0, 12.0.0)` only (from 11.0.2: `[11.0.1, 12.0.0)`). No API change: `scripts/apicompat.py` compares the 11.x assemblies with 10.0.0 in assembly mode and accepts no break. The platform `Microsoft.Extensions.Logging.Abstractions`, `Options` and `DependencyInjection.Abstractions` references are dropped from the projects (they ship with .NET 11, NU1510); the types stay available to consumers through the framework. MailKit 5, Twilio 8.2, SendGrid 9.29 and Azure.Storage.Queues 12.28 run unchanged on net11.0 (all 750 tests pass on SDK 11.0.100).

**8.x to 10.x (the same rows apply when you come from 8.x):** prerequisites net10.0 or later and `TabTabGo.Core` 10.0.1 or later (`[10.0.1, 11.0.0)` on the v10 line, `[11.0.1, 12.0.0)` on this line). Microsoft.Extensions.* 10 (11 on this line), MailKit 5, Twilio 8.2 and
Azure.Storage.Queues 12.28 arrive transitively. Every row is a deliberate change; the API compatibility check of the v10 line against 8.0.1
reported exactly one break (B10-15).

| Id | Change | What to do |
|---|---|---|
| B10-1 | net10.0 only; `TabTabGo.Core` `[10.0.1, 11.0.0)` (`[11.0.1, 12.0.0)` on the v11 line) | move the consumer to .NET 10 and Core 10 |
| B10-2 | `Senders` / `Recipients` setters **replace** the participants of that type (they merged); the getters never throw and return a new list; `AddSender` / `AddRecipient` add | code that relied on the merge assigns the full list |
| B10-3 | email `SendMessage` throws `MessageException` on a provider failure, with or without a message service (it returned true without one) | catch `MessageException` (HTTP 502) |
| B10-4 | text `SendMessage` throws `MessageException` instead of returning false | catch `MessageException` (HTTP 502, or the provider code such as `TWILIO_30003`) |
| B10-5 | `Broadcast(message, saveMessage)` sends on email and text; `UpdateMessage` throws `NotSupportedException` on every channel | remove calls that expected `NotImplementedException` |
| B10-6 | SMTP transport is MailKit: strict TLS; port 465 is implicit TLS; STARTTLS on other ports when `EnableSSL`; no authentication when `UserName` is empty; `Timeout` (30 s) applies to every network call; with no `ServerPort` the port is 465 for `SslOnConnect`, 587 for `StartTls`, and for `Auto` 587 with `EnableSSL` and 25 without; the callback overloads `await` the send and call the callbacks of that send only (`successCallback` / `errorCallback` properties are no longer assigned); the default port is no longer written back into `Port`; `AllowInvalidCertificates` and `Security` (`Auto`, `None`, `StartTls`, `SslOnConnect`) are new | re-test your relay in a trial; set `Security` explicitly when `Auto` is wrong for it |
| B10-7 | `NotificationManager` sends; `Broadcast(string, string, ...)` is `[Obsolete]` and throws `MESSAGING_NO_RECIPIENTS`; `Notify(..., save)` is honoured; the list overload sends the title; recipients that are not devices with a token are skipped; the provider is matched ordinally; status is `Draft` then `Sent` or `Fail` (recorded after the results are known) | none |
| B10-8 | `MobileParticipant` equality includes `Token` and `NotificationProvider` | sets and dictionaries of mobile participants |
| B10-9 | `MessageResult.Exception` and `MessageFile.Content` are not serialised (either JSON engine) | persisted results lose stack traces (intended) |
| B10-10 | IMAP: strict certificates (`AllowInvalidCertificates` is the opt-out); the client is `IDisposable` / `IAsyncDisposable`; `SendEmail` throws `NotSupportedException`; connect, login and a missing folder throw `MessageException` (`MESSAGING_IMAP_CONNECT_FAILED`, `MESSAGING_IMAP_LOGIN_FAILED`, `MESSAGING_IMAP_FOLDER_NOT_FOUND`, 404) instead of `Exception`; SORT is used only when the server offers it; attachment bytes are the decoded content | catch `MessageException`; dispose the client |
| B10-10a | `EmailConfiguration.AllowInvalidCertificates` was IMAP-only on 8.0.1. On 10 / 11 it ALSO disables SMTP certificate validation (a warning on each send). **What to do:** a host that sets it only for IMAP binds IMAP and SMTP to separate configuration sections, so the SMTP section keeps the default (false). |
| B10-12 | Expo payload: priority `Low` is sent as `normal` (and `Normal` as `default`), `badge` is numeric, `ttl` and `expiration` are separate fields (the default `ttl` is left out when the message has its own `expiration`), the caller's `Properties` are untouched, results follow the order of the devices given (not `DisplayName`), the HTTP status decides success | none |
| B10-13 | logs and exception text contain no bodies, numbers, addresses, subjects, tokens or queue payloads | log queries that searched message text |
| B10-14 | the `BaseEmailMessagingClient` / `BaseTextMessagingClient` constructors and abstract members keep their shape (nullable annotations only) | none |
| B10-15 | **`Message`, `Participant`, `MessageFile` are `TabTabGo.Core.Entities.Entity`.** `Properties` is an obsolete alias of `ExtraProperties` (typed `IDictionary<string, object?>`, not serialised; the bag is flattened by both JSON engines). `Message.UpdatedDate` is a non-nullable `DateTimeOffset` (it was `DateTimeOffset?`). New members: `CreatedBy`, `UpdatedBy`, `IsEnabled` | compare `UpdatedDate` to `default`; map or ignore the new members when you persist the models |
| B10-16 | `MessageException` carries the HTTP status of its code: 400 `MESSAGING_NO_RECIPIENTS`, 404 `MESSAGING_IMAP_FOLDER_NOT_FOUND`, 502 `MESSAGING_EMAIL_SEND_FAILED`, `MESSAGING_TEXT_SEND_FAILED`, `NOTIFICATION_FAILED`, `MESSAGING_QUEUE_SEND_FAILED`, 503 `NOTIFICATION_PROVIDERS_NOT_FOUND`, `MESSAGING_TIMEOUT`; 500 otherwise | hosts using Core's middleware return these statuses |
| B10-17 | the failed-email code is `MESSAGING_EMAIL_SEND_FAILED` (8.x: `SEND_MESSAGE_EMAIL_FAILED`) | callers that compare the code string |

Changes found while implementing v10 that are **not in spec 6.4** (B10-18 to B10-22, accepted in spec section 6.4):

| Id | Change | What to do |
|---|---|---|
| B10-18 | `SendText` on Twilio returns a result with `Properties["failed"]` when only some recipients failed; a total failure is a `MessageException` whose `Message` is generic and whose `Detail` holds Sid, error code and Twilio's message; a provider exception never escapes as `AggregateException`; SmartSmsGateway wraps HTTP failures in `MessageException` | catch `MessageException` |
| B10-19 | `AzureStorageQueueManager` keeps one client per queue name, creates the queue once and no longer calls `Exists`; a blank queue name throws `ArgumentException`; a failed send is a `QueueException` (it could be dropped silently before) | none |
| B10-20 | SendGrid, Twilio, SmartSmsGateway and Expo use named `HttpClient`s from `IHttpClientFactory` when registered (`AddTabTabGo*` registers them); SendGrid failures are results with `ErrorCode` and a sanitised `MessageException` instead of a raw `Exception` | register through `AddTabTabGo*` |
| B10-21 | redaction masks a credential through the next white space in `key=value` text and keeps the JSON shape in JSON (`{"password":"[secret]"}`); a `Basic` token without digits is masked; credential names are any name ending in api/access/account/private key, token, secret, password, passwd or pwd, plus `sig`, `signature` and `<x>_sig` (one expression shared with v8 through `RedactionParityTests`; round 2 added the secret / shared / signing / auth / encryption key names, `pass`, `key`, the XML element form and `Authorization:` with any scheme) | none |
| B10-22 | `AzureStorageQueueManager`: one public constructor (8.x options one); the `QueueServiceClient` path is `AddTabTabGoAzureStorageQueue(services, client)` or `AzureStorageQueueManager.Create(client, logger)` | hosts that register options and a client (Lisa 2's WebApi and Client.Api) keep the options path, as on 8.x; the client path is used only through the extension or `Create`. (An earlier v10 snapshot used the client whenever one was registered; that behaviour is gone) |
| B10-23 | (rev 10 R51, SB ruling) email `SendMessage` wraps every exception that is not a `MessageException` or `OperationCanceledException` (`FormatException` from an address, `UriFormatException`, an attachment `IOException`, a library exception) in `MessageException` (`MESSAGING_EMAIL_SEND_FAILED`, HTTP 502) whose `InnerException` is the redacted copy (type name and stack frames kept). The v10 first cut, 8.0.1 and 6.x rethrew the raw exception. The `Fail` status is written with `CancellationToken.None`, and a throwing status service never replaces the exception | callers that caught `FormatException` / `InvalidOperationException` around `SendMessage` catch `MessageException` and inspect `InnerException`'s type name |
| B10-24 | (rev 10 C4) SMTP and IMAP bind their own options types, `SmtpConfiguration` / `ImapConfiguration` (both `EmailConfiguration`), so the two never merge. `IOptions<EmailConfiguration>` still resolves, mirroring the first provider registered, but **the clients no longer read it** | a host that changes `EmailConfiguration` after `AddTabTabGoSmtpEmail` / `AddTabTabGoImapEmail` (`Configure` / `PostConfigure`, for example a password from a vault) configures `SmtpConfiguration` / `ImapConfiguration` instead; otherwise the change is silently ignored |
| B10-25 | (rev 10 C9) text `SendMessage` with a message service calls `IMessageService.Exists(message.Id)` and calls `Create` only when the id is empty or `Exists` is false (a re-send no longer duplicates the row). The library never called `Exists` before | implement `Exists` in your message service; a stub that throws fails every recorded text send |
| B10-26 | (rev 10 C11) SmartSmsGateway: `RequestUrl` must be an absolute **https** URL (start-up validation fails on `http://`); `unicode=1` is sent when the text has a character outside GSM 03.38 (always `0` before); `Properties["error"]` is redacted and capped | move the gateway URL to https before upgrading |
| B10-27 | (rev 10 C6) SendGrid: `EmailConfiguration.Timeout` (default 30 s) bounds the whole call, send and read of the answer (it was unbounded); a timeout is a failed result with `MESSAGING_EMAIL_SEND_FAILED`, a cancelled caller token still throws; an error with no body reports the HTTP status in `Detail` | raise `Timeout` if a slow relay needs more than 30 s |
| B10-28 | (rev 10 C5, C7) IMAP honours `EmailConfiguration.Security`: `StartTls` requires STARTTLS (a server without it fails instead of falling back to clear text), `SslOnConnect` and `None` are explicit, and `Auto` keeps the 8.x behaviour (implicit TLS with `EnableSSL`, otherwise STARTTLS when offered). SMTP with no `ServerPort` uses 465 for `SslOnConnect`, 587 for `StartTls`, 25 for `None`. Twilio WhatsApp sends from `WhatsAppSenderId` when it is set (fallback `SenderId`); a WhatsApp-only registration validates with `WhatsAppSenderId` alone | set `Security` explicitly per server; set `WhatsAppSenderId` when the WhatsApp number differs from the SMS sender |
| B10-29 | (rev 17 R87–R90, SB rulings; rev 18 R102: the release-notes wording) a cancelled send is recorded as `Fail` (with `CancellationToken.None`; a failing status service never masks the cancellation) by email, text and notifications alike, and the `OperationCanceledException` propagates unwrapped. An SMTP disconnect failure after the relay accepted the message no longer turns a delivered send into a failed one. SmartSmsGateway fails when every recipient answer failed (a partial success returns `Properties["failed"]`). The WhatsApp `whatsapp:` prefix is added only when missing. The IMAP validator rejects a `Timeout` that is not positive, `InfiniteTimeSpan` included | a host that retries `Fail` rows now also retries cancelled sends, whose delivery is unconfirmed; a caller that relied on a cancelled send leaving the row at `Draft` (notifications) or `Created` (text) now sees `Fail`; email already recorded `Fail` on cancellation (unchanged) |
| B10-30 | (round 4 / 5 patch) a SmartSmsGateway `responses` entry that is not a JSON object (an array, `null` or a bare value inside the array) counts as a failed answer, so the partial-success rule decides: earlier delivered recipients are kept (`failed` counts the entry), and a send whose every answer failed throws `MessageException` (`MESSAGING_TEXT_SSG_SEND_ERROR`) instead of a raw `ArgumentException` / `InvalidOperationException`. A `responses` value that is not an array (an object or a scalar) throws the same exception; `"responses": null` stays "no answers". The IMAP and SMTP start-up validators require `EmailConfiguration.Timeout` of at least 1 millisecond (a smaller positive value was truncated to 0 ms and failed at connect). The Twilio WhatsApp `whatsapp:` channel prefix is normalised to lower case when given in another case (`WhatsApp:+1...` is sent as `whatsapp:+1...`). **R92c:** the `IEnumerable<string>` `SendEmail` overload without a `from` now calls the `MailAddress` overload with `ConfiguredFrom()` instead of the `ToString()` string round trip, so a quoted `FromEmailDisplay` (`He said "hi"`) is no longer escaped; a subclass that overrides only the string-from overload is no longer reached from this path (override the `MailAddress` overload). **What to do:** a `Timeout` below 1 ms was never usable; subclasses that overrode only the string-from overload move their override to the `MailAddress` overload. |

**Upgrading a consumer (what net10 forces).** Moving to net10 means Microsoft.Extensions.* 10: a consumer that pins `Microsoft.Extensions.*`,
`Microsoft.AspNetCore.*` or `Microsoft.EntityFrameworkCore.*` packages at 8.x in its own projects gets **NU1605** (package downgrade) and must move
those pins to 10.x first (Lisa 2 pins several at 8.x). Third-party packages built against EF Core 8 block the same way: for example
`Z.EntityFramework.Plus.EFCore` 8.x does not restore next to EF Core 10, so consumers must upgrade their EF-dependent third-party packages to
EF Core 10 builds before taking `TabTabGo.Messaging` 10 (and `TabTabGo.Core` 10).

**Registration by type keeps working.** `AzureStorageQueueManager` has exactly one public constructor, the 8.x one
(`IOptions<AzureStorageConfiguration>`, `ILogger<AzureStorageQueueManager>`), so `AddSingleton<IQueueManager, AzureStorageQueueManager>()`
resolves it as on 8.x, also when a `QueueServiceClient` is registered next to the options (the options path is used). The client path is explicit:
`AddTabTabGoAzureStorageQueue(services, queueServiceClient)` or, outside dependency injection, `AzureStorageQueueManager.Create(client, logger)`.
Tests pin the shapes; every other client resolves by type with and without its optional services.

**Registration (FR-17).** Each provider package has `AddTabTabGo*` extension methods in `Microsoft.Extensions.DependencyInjection`
(`AddTabTabGoSmtpEmail`, `AddTabTabGoImapEmail`, `AddTabTabGoSendGridEmail`, `AddTabTabGoTwilioSms`, `AddTabTabGoTwilioWhatsApp`,
`AddTabTabGoSmartSmsGateway`, `AddTabTabGoExpoNotifications`, `AddTabTabGoAzureStorageQueue`). Each takes a configuration section or an
`Action<TOptions>`, validates the required options at start-up (`ValidateOnStart`; the failure names the option, never a value) and
registers the client with the right lifetime.

## 5. Send contract and error codes

One contract for every channel (ADR 0005):

- `SendMessage` and `Broadcast` return `true` on success and throw `MessageException` on failure, with or without an
  `IMessageService`. The status sequence is `Draft` then `Sent` or `Fail`, each recorded once and only when a service exists.
- A partial success (some recipients failed) returns `true`; the failures are counted in the result.
- `SendEmail` / `SendText` return a `MessageResult`; invalid input throws `ArgumentException`.
- No automatic retry on any send. Network calls honour the `CancellationToken`. `EmailConfiguration.Timeout` (default 30 s) bounds every SMTP and IMAP
  network call and the whole SendGrid call (send and read of the answer, through a linked cancellation token; a timeout is a failed result with
  `MESSAGING_EMAIL_SEND_FAILED`, a cancelled caller token still throws `OperationCanceledException`). A SendGrid error with no body still carries the
  HTTP status code in `MessageException.Detail`. Twilio, SmartSmsGateway and Expo use the timeout of their `HttpClient` / the Twilio SDK; they have no option.
- A malformed address in an `EmailMessage` (`FormatException`), and any other non-`MessageException` failure of a send, is wrapped in a
  `MessageException` whose inner exception is the redacted copy, on the email and text paths (`NotificationManager` rethrows the original exception: only the `Fail` recording is shared); the `Fail` status is written with
  `CancellationToken.None`, and a status service that throws while recording `Fail` never replaces the exception the caller receives.
- **What `SendMessage` does not carry over.** Text (Twilio, SmartSmsGateway) ignores `Message.Files`: the files are not sent, and nothing is logged
  about it. Email `SendMessage` builds the send from the sender, recipients, cc, bcc, subject, body and files: `ReplyTo` of the message is not set
  on the outgoing mail (use `SmtpEmailMessagingClient.SendEmail(..., replyTo, ...)`). Text `SendMessage` creates the message in the message service
  only when `IMessageService.Exists(message.Id)` is false (or the id is empty), so a re-send of a stored message does not duplicate its row.
- `UpdateMessage` throws `NotSupportedException`.

| Code | HTTP | When |
|---|---|---|
| `MESSAGING_NO_RECIPIENTS` | 400 | no recipient of the channel's kind |
| `MESSAGING_IMAP_FOLDER_NOT_FOUND` | 404 | the IMAP folder does not exist |
| `MESSAGING_EMAIL_SEND_FAILED` | 502 | an email send failed |
| `MESSAGING_TEXT_SEND_FAILED` | 502 | a text send failed (provider codes such as `TWILIO_30003` are kept) |
| `NOTIFICATION_FAILED` | 502 | every device failed, or no provider handled the devices |
| `MESSAGING_QUEUE_SEND_FAILED` | 502 | a queue send failed (`QueueException`) |
| `NOTIFICATION_PROVIDERS_NOT_FOUND` | 503 | no notification provider is registered |
| `MESSAGING_IMAP_CONNECT_FAILED` / `MESSAGING_IMAP_LOGIN_FAILED` | 500 | IMAP connect or login failed |

`MessageException.Message` is a generic, client-safe text chosen from the code; the provider text is redacted into `Detail` and
`ToString()` for server-side logs and is never serialised. `InnerException` is a redacted copy of the provider exception.

## 6. Logging and redaction

Logs and exception text carry ids, counts, provider names, status and error codes, never a message body, subject, file content, phone
number, email address, push token or queue payload. Free text that must be kept (provider errors, status lines) goes through
`MessageRedaction`: addresses and runs of four or more digits are replaced (OTPs included); `HTTP/1.1 503`, SDK versions such as
`8.0.400` and three-digit status codes survive. Secrets are masked (the value only):
- `key=value`, `key: value` and JSON credentials whose name **ends in** api key, access key (also shared / secret access key), account key,
  private key, secret / shared / signing / auth / encryption key, token, secret, password, passwd or pwd, with any prefix (`client_secret`, `refresh_token`,
  `AccountKey`, `private_key`, `signing_key`), plus `sig`, `signature`, `pass` and `key` as whole names, and `<x>_sig` / `<x>-sig`; the XML element form
  (`<Password>x</Password>`, `<ApiKey>x</ApiKey>`) is masked too; names that only start with a word (`tokenizer`, `token_count`, `password_hash`) are kept. A JSON
  key written with `\uXXXX` escapes (also escaped twice) is decoded first; JSON serialised into a string (`{\"password\":\"[secret]\"}`) keeps its
  shape. A four-digit escape in a key is also rewritten by the digit rule (`"\u0074oken"` appears as `"\u[number]oken"`); the value is still masked.
- A `<credential name>: <word>` phrase is masked even when the word is not a secret: `signature: valid` and `Invalid token: expired`
  appear as `signature: [secret]` / `Invalid token: [secret]` in `Detail` and `ToString()`.
- An unterminated quote is masked to the end of the line.
- `Authorization:` with any scheme (`Token`, `Digest`, `Basic`, a bare value) masks the rest of the line; the Azure Storage text `The MAC signature found in
  the HTTP request '<sig>' ...` masks the signature.
- E-mail addresses, also URL-encoded (`john.doe%40example.com`, `mailto%3Ajohn%40example.com`); digit runs of four or more digits whatever the
  separator (space, `-`, `(`, `)`, `.`, `/`); every dotted quad (an IPv4 address, `[ip]`). A dotted version survives only as three groups
  (`8.0.400`, `11.0.0`): `8.0.400.1` is an address and `07.12.34.56.78` a phone number.
- `Authorization: Basic <anything>`, a bare `Basic <base64-looking token>`, `Bearer <token>`, `Bearer: <token>` and `Bearer=<token>` (up to the next white space, comma, semicolon or quote), SendGrid keys and Expo push
  tokens.

The text is cut to 200 characters.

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

- It does **not** recognise secrets under other names (`credential`, `auth`, `session`, cookies); `X-Amz-Signature` is masked, and `key` and `pass` are masked as
  whole names only, never as the end of another word (`monkey`, `bypass`), or a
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

## 7. Testing

Three tiers (ADR 0004), all offline; the live provider tests were deleted:

| Tier | Needs | What |
|---|---|---|
| Unit | nothing (a network guard fails any test that opens a socket) | `TabTabGo.Messaging.*.Tests`: Moq on the provider interfaces (`ISmtpClient`, `IImapClient`, `ITwilioRestClient`, `QueueServiceClient`), recorded-HTTP handlers for SendGrid, Expo and SmartSmsGateway |
| Integration | loopback; Docker for Azurite | `TabTabGo.Messaging.IntegrationTests`: an in-process SMTP server, an in-process IMAP server, a loopback TLS listener for the IMAP certificate check, and an Azurite container (image pinned by digest) for the Azure queue |
| Live smoke | - | not shipped on this line |

```
dotnet test --solution TabTabGo.Messaging.sln -c Release --coverlet --coverlet-output-format cobertura --results-directory coverage
dotnet test --solution TabTabGo.Messaging.sln -c Release --filter-not-trait "Category=Integration" --ignore-exit-code 8   # unit tier only
python3 scripts/coverage-gate.py coverage     # unit tier: line 85 / branch 75 on the src/ totals, and every method, constructor, static constructor, local function and accessor has a unit test (only lambdas and closure classes are exempt; the integration report is ignored); prints the merged report files, per-assembly numbers (information) and any untested method; fails closed when a report cannot be attributed to one test project, a unit test project has no report or more than one, or a package's data is missing (delete coverage/ first)
python3 scripts/mutation-check.py             # mutation table, on a scratch clone of HEAD (never the working tree)
```

## 8. Building and releasing

- The stable dispatch fallback relies on repository rulesets (owner settings): tag protection for `v*`, no branches named `v*`, and a ruleset on
  `releases/**` branches (the dispatch runs from `master` or `releases/v*`, and the guard scripts it trusts come from that ref).
- `global.json` pins the SDK (11.0.100, `latestPatch`) and selects the Microsoft.Testing.Platform runner for `dotnet test`;
  `Directory.Build.props` holds the version (`VersionPrefix` / `VersionSuffix`) and metadata; `Directory.Packages.props` holds all
  package versions (Central Package Management).
- `TabTabGo.Core` is resolved from the bounded range `[11.0.1, 12.0.0)` (published on nuget.org). To build against an unreleased Core, use a
  local pack: `python3 scripts/local-core.py` writes the git-ignored `nuget.local.config`; then
  `export TabTabGoCoreVersion=11.0.1-local.<sha>` and `dotnet restore --configfile nuget.local.config`.
- **Lock files** are committed and restore is always `--locked-mode` (CI and release). A lock file that records a locally packed Core
  fails CI restore, and `release.yml` refuses a lock file that mentions `-local` (`require_lock_files.py`). Regenerate them with
  `python3 scripts/refresh-locks.py` and commit.
- `dotnet tool restore` installs the pinned ApiCompat tool (`.config/dotnet-tools.json`, exact version, no roll-forward).
  `python3 scripts/apicompat.py` compares the built assemblies with the previous release of the same line (11.0.1) in assembly mode:
  a patch release may neither remove nor add public API, so the comparison runs in strict mode (derived: the baseline has the same
  major.minor as `VersionPrefix`) and no suppression file exists. `--baseline-dir <folder with 11.0.1 nupkgs packed from the v11.0.1 tag>`
  locally; on CI it downloads 11.0.1 from nuget.org and checks the SHA-256 values pinned in the script (`BASELINE_SHA256`: the SHA-256
  of the published nuget.org 11.0.1 packages; a missing or mismatched pin stops download mode). The run fails closed: an unresolved
  reference, or a missing targeting pack of the line's .NET major, fails it.
- `ci.yml` validates pull requests (never publishes, no secrets). `release.yml` runs on a `v*` tag: the guard checks the tag
  (ASCII digits, no leading zeros) against the release branch, the TFM, `VersionPrefix[-VersionSuffix]` (the full tag version) and
  `global.json`; it builds with warnings as errors, runs the tiers, the unit-tier coverage gate, the audit (no allow-list) and, last,
  apicompat, then packs and inspects the 12 packages, then publishes after `check_not_published.py` (a version already on nuget.org fails the re-run);
  stable releases through the protected environment or the dispatch fallback. Publishing uses trusted
  publishing; every action is pinned by SHA. Nothing is pushed, tagged or published from a developer machine.
- **Stable publishing fails closed**: the `publish-stable` job needs `STABLE_PUBLISH_MODE` = `environment` (public repository,
  `nuget-stable` environment with a required reviewer); otherwise the only stable path is the `workflow_dispatch` run from `master` or
  `releases/v*` by an actor in `RELEASE_APPROVERS` (first attempt only).

## 9. License

MIT. See `LICENSE`.
