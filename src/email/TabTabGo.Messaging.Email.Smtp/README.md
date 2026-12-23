# TabTabGo.Messaging.Email.Smtp

`SmtpEmailMessagingClient` sends email over SMTP with MailKit: a fresh client per send (created by `ISmtpClientFactory` and disposed),
strict TLS, authentication only when a user name is set, a timeout and the cancellation token on every call.

## Install

```
dotnet add package TabTabGo.Messaging.Email.Smtp
```


## Register

```csharp
services.AddTabTabGoSmtpEmail(configuration.GetSection("Email"));   // or o => { o.Server = ...; }
```

`Server` is required, `ServerPort` must be 0 to 65535 and `Timeout` at least 1 millisecond; a failure stops the host at start-up.

## Configure

`EmailConfiguration`: `Server`, `ServerPort` (0 selects 587 with SSL and 25 without), `EnableSSL`, `Security` (`Auto`: port 465 is implicit TLS, other ports use STARTTLS; or `None`, `StartTls`, `SslOnConnect`), `UserName`, `Password` (from your secret store), `AllowInvalidCertificates` (default false, logs a warning), `Timeout` (30 s), `FromEmail`, `FromEmailDisplay`. **On 10 / 11 `AllowInvalidCertificates` also disables SMTP server-certificate validation** (it was IMAP-only on 8.0.1), and a warning is logged on each send; a host that set it only for IMAP must bind IMAP and SMTP to separate configuration sections.

## Use

```csharp
var result = await client.SendEmail(new[] { new MailAddress("to@example.com") }, "Subject", "Body", isBodyHtml: false);
// or: await client.SendMessage(emailMessage);   // true, or MessageException
```

## Errors

`SendEmail` returns a failed `MessageResult` (`ErrorCode` `MESSAGING_EMAIL_SEND_FAILED`, a client-safe `ErrorMessage`, a sanitised `Exception`) and the callback overloads call the error callback of that send; cancellation throws `OperationCanceledException`. `SendMessage` throws `MessageException` (502).

## Limitations

No retry. The callback overloads await the send. `successCallback` / `errorCallback` are no longer assigned (they were shared by concurrent sends).

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.

## Options and default port

The options type is `SmtpConfiguration` (an `EmailConfiguration`), bound separately from the IMAP options. With no `ServerPort` the port is 465 for `Security = SslOnConnect`, 587 for `StartTls`, 25 for `None`; for `Auto` it is 587 with `EnableSSL` and 25 without.
