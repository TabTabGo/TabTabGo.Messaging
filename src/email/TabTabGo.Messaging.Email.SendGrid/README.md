# TabTabGo.Messaging.Email.SendGrid

`SendGridEmailMessagingClient` sends email through the SendGrid v3 API over the named `HttpClient` `TabTabGo.Messaging.SendGrid` (from `IHttpClientFactory`; a shared client when none is registered).

## Install

```
dotnet add package TabTabGo.Messaging.Email.SendGrid
```


## Register

```csharp
services.AddTabTabGoSendGridEmail(configuration.GetSection("SendGrid"));
```

`ApiKey` is required. The constructor shapes of 8.0.1 still bind (`(logger, options, messageService)` and `(logger, options, messageService = null, httpClientFactory = null)`).

## Configure

`SendGridConfiguration`: `ApiKey` (from your secret store), `Server`, `Version`, `UrlPath`, `EnableClickTracking`, `EnableTextClickTracking`; plus `FromEmail` / `FromEmailDisplay`.

## Use

```csharp
var result = await client.SendEmail(from, to, cc, bcc, "Subject", "<b>Hi</b>", isBodyHtml: true, files, MessagePriority.High);
```

## Errors

A rejected request or a transport failure is a failed `MessageResult` (`MESSAGING_EMAIL_SEND_FAILED`, a generic `ErrorMessage`, a sanitised `Exception`); a null or empty recipient list throws `ArgumentException`; the token cancels.

## Limitations

No retry. High and low priority are sent as `X-Priority` and `Importance` headers.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-27 requests use one `HttpClient` (named `TabTabGo.Messaging.SendGrid` from `IHttpClientFactory` when registered, with or without an `IMessageService`; else a shared one) instead of one per email. Register with `services.AddHttpClient("TabTabGo.Messaging.SendGrid")` to control it; the 8.0.0 constructor keeps its binary signature (the message service is required in source), a four-argument constructor with optional parameters was added (a two-argument call binds to it), and the package now references `Microsoft.Extensions.Http`.

## Timeout

`EmailConfiguration.Timeout` (default 30 s) bounds the whole call; a timeout is a failed result (`MESSAGING_EMAIL_SEND_FAILED`). An error answer with no body reports the HTTP status code in `MessageException.Detail`.
