# TabTabGo.Messaging

Port-and-adapter packages for outbound and inbound messaging: email (SMTP, IMAP, SendGrid), text (Twilio SMS and
WhatsApp, SmartSmsGateway), push (Expo) and queues (Azure Storage). Used by Lisa 2, VPortal and Techio EPMi.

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

Run the migration script on a branch of the consumer (dry run is the default):

```
python3 tabtabgo/scripts/migrate-messaging-namespaces.py <consumer-repo-path>          # shows the diff
python3 tabtabgo/scripts/migrate-messaging-namespaces.py <consumer-repo-path> --apply  # writes it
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
| B8-3 | `AzureStorageQueueManager.AddToQueue` throws `QueueException` (was `TTG.Core.TTGException`) |
| B8-4 | `MessageException` derives from Core's `ApiException` (status 500, `Code` = `ErrorCode`). Core renders `Message` to API clients whatever the status, so `Message` is now a **generic, client-safe text chosen from the error code**; the text you pass (provider error text, status lines) is kept redacted (emails and phone-number-like digit runs replaced, 200 characters) in the new `Detail` property and in `ToString()` for server-side logs, and is never serialised. Code that read provider text from `ex.Message` must read `ex.Detail` or the inner exception |
| B8-5 | the FCM package and `Notification.Configuration` are gone |
| B8-6 | SMTP attachment content types come from MimeKit's table |

A compatibility shim is deliberately not shipped (ADR 0008): the namespaces changed, so type forwarding cannot work.

### 8.0.1 fixes (new ids only)

MSG-11 (failed email send reported as success), MSG-12 (null cc/bcc), MSG-27 (SendGrid client per email), MSG-32 (IMAP
accepted every certificate), MSG-43 (text `SendMessage` without a message service), MSG-53 (notification manager never
sent), MSG-60 (Expo custom data crash). Each has a named test in `TabTabGo.Messaging.Tests`.

## 4. Upgrading 8.x to 10.x

See the B10 rows of the specification (`tabtabgo/docs/messaging-modernization/spec.md` section 6.4). The v10 line is
not part of this branch.

## 5. Send contract and error codes

v8 keeps the 6.x send behaviour. The single send contract (throw `MessageException` on a provider failure, no
retries) arrives on v10 (ADR 0005). Status codes per error code arrive on v10; on v8 `MessageException` is HTTP 500.

## 6. Logging and redaction

v8 keeps the 6.x logging. Message content and addresses are removed from logs on v10 (FR-15).

## 7. Testing

Three tiers (ADR 0004):

| Tier | Category | Needs | Command |
|---|---|---|---|
| Unit | none | nothing (no network; a network guard fails any socket use) | `dotnet test --filter "Category!=Integration&Category!=Live"` |
| Integration | `Integration` | Docker (Azurite container); skipped with a message when Docker is absent | `dotnet test --filter "Category=Integration"` |
| Live smoke | `Live` | environment variables; never in CI | not part of the v8 line |

## 8. Building and releasing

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
- `ci.yml` validates pull requests (never publishes, no secrets). `release.yml` runs on a `v*` tag, checks the tag
  against the release branch, the TFM, `VersionPrefix` and `global.json`, builds, tests, packs and inspects the 12
  packages, then publishes (pre-releases automatically, stable releases after approval).

## 9. License

MIT. See `LICENSE`.
