# TabTabGo.Messaging.Text.SmartSmsGateway

`SmartSmsGatewayMessagingClient` sends SMS through the SmartSmsGateway HTTP API.

## Install

```
dotnet add package TabTabGo.Messaging.Text.SmartSmsGateway
```

## Register

```csharp
services.Configure<SmartSmsGatewayConfiguration>(configuration.GetSection("SmartSmsGateway"));
services.AddScoped<ITextMessagingClient, SmartSmsGatewayMessagingClient>();
```

## Configure

`SmartSmsGatewayConfiguration`: `Username`, `Password` (from your secret store), `RequestUrl`, `SenderId`.

## Use

```csharp
await sms.SendText(new[] { "+15550100" }, "Hello");
```

## Errors

A provider error is thrown as `MessageException`.

## Limitations

Only text content is supported.

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
