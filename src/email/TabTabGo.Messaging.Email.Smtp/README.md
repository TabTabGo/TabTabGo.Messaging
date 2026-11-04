# TabTabGo.Messaging.Email.Smtp

`SmtpEmailMessagingClient` sends email over SMTP using `System.Net.Mail` (MailKit arrives on v10). Attachment content
types come from MimeKit's `MimeTypes` table.

## Install

```
dotnet add package TabTabGo.Messaging.Email.Smtp
```

## Register

```csharp
services.Configure<EmailConfiguration>(configuration.GetSection("Email"));
services.AddScoped<IEmailMessagingClient, SmtpEmailMessagingClient>();
```

## Configure

`EmailConfiguration` (see `TabTabGo.Messaging.Email`): `Server`, `ServerPort`, `EnableSSL`, `UserName`, `Password`
(from your secret store), `FromEmail`, `FromEmailDisplay`.

## Use

```csharp
await client.SendEmail(new[] { new MailAddress("to@example.com") }, "Subject", "Body", isBodyHtml: false);
```

## Errors

Failures are returned in `MessageResult` (and through the optional error callback overloads).

## Limitations

6.x behaviour retained on v8: shared callbacks per instance, no retry.

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
