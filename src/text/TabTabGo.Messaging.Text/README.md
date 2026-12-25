# TabTabGo.Messaging.Text

The text-message port (`ITextMessagingClient`), `TextMessage`, `TextConfiguration` (`SenderId`) and
`BaseTextMessagingClient`.

## Install

```
dotnet add package TabTabGo.Messaging.Text
```

## Register

Register one provider (`.Twilio` or `.SmartSmsGateway`) as `ITextMessagingClient`.

## Configure

`TextConfiguration.SenderId`; provider options in the provider packages.

## Use

```csharp
var result = await client.SendText(new[] { "+15550100" }, "Your code is 1234");
```

## Errors

Provider failures are returned in `MessageResult` (v8 keeps the 6.x contract).

## Limitations

WhatsApp is text only. `SendMessage` without an `IMessageService` is fixed in 8.0.1 (MSG-43).

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-43 `SendMessage` works without an `IMessageService`.
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
