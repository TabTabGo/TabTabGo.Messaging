# TabTabGo.Messaging.Text.Twilio

`TwilioSmsMessagingClient` and `TwilioWhatsAppMessagingClient` send one message per recipient. Each client owns one REST client built from its own options (never the process-global `TwilioClient.Init`), so two accounts can send in parallel.

## Install

```
dotnet add package TabTabGo.Messaging.Text.Twilio
```


## Register

```csharp
services.AddTabTabGoTwilioSms(configuration.GetSection("Twilio"));       // ITextMessagingClient
services.AddTabTabGoTwilioWhatsApp(configuration.GetSection("Twilio")); // TwilioWhatsAppMessagingClient
```

`AccountsId`, `AuthToken` and `SenderId` or `MessagingServiceSid` are required.

## Configure

`TwilioConfiguration`: `AccountsId`, `AuthToken` (from your secret store), `SenderId`, `MessagingServiceSid` (used instead of the sender when set).

## Use

```csharp
var result = await sms.SendText(new[] { "+971500000000" }, "Your code is ...");
var sids = (string[])result.IdentifierToken!;
```

## Errors

A total failure is a `MessageException` with the provider code (`TWILIO_<code>`), a generic `Message` and a `Detail` of Sid, error code and Twilio's message; a partial failure returns `Succeeded = true` with `Properties["failed"]`; no raw provider exception or `AggregateException` escapes. Logs carry Sid, error code and counts, never the body or a number.

## Limitations

WhatsApp is text only; no retry; Twilio has no timeout option here.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.

## WhatsApp sender, HTTP transport, files

`TwilioConfiguration.WhatsAppSenderId` (optional) is the sender of `TwilioWhatsAppMessagingClient`; it falls back to `SenderId`. All Twilio clients of the process share one `HttpClient` (a pooled `SocketsHttpHandler`), so a client per DI scope no longer creates a handler per scope. `Message.Files` are not sent by `SendMessage` (Twilio text is text only).
