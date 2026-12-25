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

`SendMessage` and `Broadcast` return `true` or throw `MessageException` (`MESSAGING_NO_RECIPIENTS` 400, `MESSAGING_TEXT_SEND_FAILED` 502 or the
provider's own code), with or without an `IMessageService`. `UpdateMessage` throws `NotSupportedException`.

## Limitations

WhatsApp is text only. No retry.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-43 `SendMessage` works without an `IMessageService`.
