# TabTabGo.Messaging.Email.SendGrid

`SendGridEmailMessagingClient` sends email through the SendGrid v3 API (SendGrid 9.29).

## Install

```
dotnet add package TabTabGo.Messaging.Email.SendGrid
```

## Register

```csharp
services.Configure<SendGridConfiguration>(configuration.GetSection("SendGrid"));
services.AddScoped<IEmailMessagingClient, SendGridEmailMessagingClient>();
```

## Configure

`SendGridConfiguration`: `ApiKey` (from your secret store), `Server`, `Version`, `UrlPath`, `EnableClickTracking`,
`EnableTextClickTracking`, plus `FromEmail` / `FromEmailDisplay` from `EmailConfiguration`.

## Use

```csharp
await client.SendEmail(new[] { new MailAddress("to@example.com") }, "Subject", "<b>Body</b>", isBodyHtml: true);
```

## Errors

A non-success SendGrid response is returned as a failed `MessageResult`.

## Limitations

v8 keeps the 6.x client-per-send behaviour (the shared `HttpClient` fix is in 8.0.1).

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-27 requests use one `HttpClient` (named `TabTabGo.Messaging.SendGrid` from `IHttpClientFactory` when registered, with or without an `IMessageService`; else a shared one) instead of one per email. Register with `services.AddHttpClient("TabTabGo.Messaging.SendGrid")` to control it; the 8.0.0 constructor keeps its binary signature (the message service is required in source), a four-argument constructor with optional parameters was added (a two-argument call binds to it), and the package now references `Microsoft.Extensions.Http`.
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
