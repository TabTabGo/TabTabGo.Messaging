# TabTabGo.Messaging.Email.Imap

`ImapEmailMessagingClient` reads a mailbox over IMAP (MailKit 4). Messages come back as `ImapEmailMessage`, attachments
as `ImapAttachment`.

## Install

```
dotnet add package TabTabGo.Messaging.Email.Imap
```

## Register

```csharp
services.Configure<EmailConfiguration>(configuration.GetSection("Imap"));
services.AddScoped<ImapEmailMessagingClient>();
```

## Configure

`EmailConfiguration`: `Server`, `ServerPort`, `EnableSSL`, `UserName`, `Password` (from your secret store).

## Use

```csharp
List<ImapEmailMessage> mails = await imap.GetMessages("INBOX", downloadAttachments: false, limit: 20);
```

## Errors

Connection and login failures throw; see the solution README for the v10 hardening.

## Limitations

IMAP is read-only (`SendEmail` is not implemented). v8 keeps the 6.x certificate and attachment behaviour (fixed on
v10 and, for certificates, in 8.0.1).

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-32 server certificates are validated by the system; set `EmailConfiguration.AllowInvalidCertificates = true` to accept an invalid one (a warning is logged).
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
