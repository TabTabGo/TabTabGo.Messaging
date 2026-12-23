# TabTabGo.Messaging.Email.Imap

`ImapEmailMessagingClient` reads a mailbox over IMAP with MailKit. It is read-only, validates the server certificate and is `IDisposable` / `IAsyncDisposable` (it disconnects and disposes the connection).

## Install

```
dotnet add package TabTabGo.Messaging.Email.Imap
```


## Register

```csharp
services.AddTabTabGoImapEmail(configuration.GetSection("Imap"));
```

`Server`, `UserName` and `Password` are required. The options type is `ImapConfiguration` (an `EmailConfiguration`), bound separately from the SMTP options, so SMTP and IMAP can be
registered together with different servers; `IOptions<EmailConfiguration>` still resolves, mirroring the first provider registered.

## Configure

`ImapConfiguration` / `EmailConfiguration`: `Server`, `ServerPort`, `EnableSSL`, `Security` (`Auto` follows `EnableSSL`: implicit TLS, or STARTTLS when offered when it is false; `StartTls` requires STARTTLS and fails instead of falling back to clear text; `SslOnConnect`; `None`), `UserName`, `Password` (from your secret store), `AllowInvalidCertificates` (default false; self-signed dev servers only; on 10 / 11 the same option also governs SMTP: certificate validation is switched off and a warning is logged on each send, while on 8.0.1 it governs IMAP only), `Timeout` (must be at least 1 millisecond; `InfiniteTimeSpan` is refused at start-up by design: MailKit would accept it, but unbounded network calls are not allowed).

## Use

The client is scoped, so resolve it from a scope (never from the root provider):

```csharp
await using var scope = serviceProvider.CreateAsyncScope();
var imap = scope.ServiceProvider.GetRequiredService<ImapEmailMessagingClient>();
List<ImapEmailMessage> mail = await imap.GetMessages("INBOX", downloadAttachments: true, limit: 20);
```

## Errors

Connect, login and a missing folder throw `MessageException` (`MESSAGING_IMAP_CONNECT_FAILED`, `MESSAGING_IMAP_LOGIN_FAILED`, `MESSAGING_IMAP_FOLDER_NOT_FOUND` 404). `SendEmail` throws `NotSupportedException` ("IMAP is read-only").

## Limitations

Read-only; one connection per client instance; SORT is used only when the server offers it (otherwise the order is by UID); attached messages are returned as `.eml` files.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-32 server certificates are validated by the system; set `EmailConfiguration.AllowInvalidCertificates = true` to accept an invalid one (a warning is logged).
