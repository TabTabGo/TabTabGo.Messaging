# TabTabGo.Messaging.Text.Twilio

`TwilioSmsMessagingClient` and `TwilioWhatsAppMessagingClient` (Twilio SDK 8.1).

## Install

```
dotnet add package TabTabGo.Messaging.Text.Twilio
```

## Register

```csharp
services.Configure<TwilioConfiguration>(configuration.GetSection("Twilio"));
services.AddScoped<ITextMessagingClient, TwilioSmsMessagingClient>();
```

## Configure

`TwilioConfiguration`: `AccountsId` (from your secret store), `AuthToken` (from your secret store), `MessagingServiceSid`, `SenderId`.

## Use

```csharp
await sms.SendText(new[] { "+15550100" }, "Hello");
```

## Errors

Failures are returned in `MessageResult`.

## Limitations

v8 keeps the 6.x process-global `TwilioClient.Init` credentials (fixed on v10): do not use two Twilio accounts in one
process.

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
