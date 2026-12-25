# TabTabGo.Messaging.Notification.Expo

`ExpoNotificationProvider` pushes to Expo in batches through the named `HttpClient` `TabTabGo.Messaging.Notification.Expo`. It returns exactly one result per device, in the order given.

## Install

```
dotnet add package TabTabGo.Messaging.Notification.Expo
```


## Register

```csharp
services.AddTabTabGoExpoNotifications(configuration.GetSection("Expo"));   // also registers NotificationManager
```

`PushUrl` must be an absolute http(s) URL and `MaxMessageSendPerRequest` 1 to 100.

## Configure

`ExpoConfiguration`: `PushUrl`, `GetReceiptsUrl`, `DefaultTtl` (60 s), `DefaultExpiration`, `MaxMessageSendPerRequest` (100).

## Use

```csharp
await notifications.Notify(new MobileParticipant { Token = token }, "Body", "Title", data: new Dictionary<string, object> { ["orderId"] = 7 });
```

## Errors

A failed batch (transport, HTTP status, unreadable body, fewer tickets than messages) fails every device of that batch with a redacted `MessageException`; the caller's message and properties are never modified.

## Limitations

Receipts are not fetched; no retry.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-60 notifications with custom data or files no longer crash; MSG-31 two devices of one user no longer crash the result map; MSG-61 results are paired with the right users and a failed batch fails every message of it.
