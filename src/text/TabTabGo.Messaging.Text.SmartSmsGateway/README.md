# TabTabGo.Messaging.Text.SmartSmsGateway

`SmartSmsGatewayMessagingClient` posts to the SmartSmsGateway HTTP API over the named `HttpClient` `TabTabGo.Messaging.SmartSmsGateway`.

## Install

```
dotnet add package TabTabGo.Messaging.Text.SmartSmsGateway
```


## Register

```csharp
services.AddTabTabGoSmartSmsGateway(configuration.GetSection("SmartSms"));
```

`Username`, `Password` and an absolute `RequestUrl` are required.

## Configure

`SmartSmsGatewayConfiguration`: `Username`, `Password` (from your secret store), `RequestUrl`, `SenderId`.

## Use

```csharp
var result = await client.SendText(new[] { "+971500000000" }, "Hello", from: "ALPHA");
```

## Errors

Every answer of the gateway is read (one id per recipient). A gateway error is a `MessageException` (`MESSAGING_TEXT_SSG_SEND_ERROR`), and so is a `responses` value that is not an array. An entry inside the array that is not a JSON object counts as a failed answer (it is in `Properties["failed"]`, with no id), so a partly delivered send stays a success and an all-failed one throws; `"responses": null` means no answers. When the gateway answers `OK` but EVERY recipient answer failed, the send throws that same `MessageException`; when only some recipients failed the result is a success and `Properties["failed"]` holds the number of failed answers; an HTTP or transport failure is `MESSAGING_TEXT_SEND_FAILED`; an unsupported content type is `MESSAGING_TEXT_SSG_NOT_SUPPORTED_TYPE`.

## Limitations

Plain text and JSON bodies only; no retry.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.

## Encoding, URL, files

The request carries `unicode=1` when the text has a character outside the GSM 03.38 alphabet (Arabic, emoji, curly quotes), `0` otherwise. `RequestUrl` must be an absolute **https** URL (the request carries the gateway credentials); an `http://` URL fails start-up validation. `Message.Files` are not sent by `SendMessage`. `MessageResult.Properties["error"]` is redacted and capped like every provider text.
