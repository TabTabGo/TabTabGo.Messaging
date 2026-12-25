# TabTabGo.Messaging.Notification.Expo

`ExpoNotificationProvider` pushes through the Expo push API.

## Install

```
dotnet add package TabTabGo.Messaging.Notification.Expo
```

## Register

```csharp
services.Configure<ExpoConfiguration>(configuration.GetSection("Expo"));
services.AddScoped<INotificationProvider, ExpoNotificationProvider>();
```

## Configure

`ExpoConfiguration`: `PushUrl`, `GetReceiptsUrl`, `DefaultTtl`, `DefaultExpiration`, `MaxMessageSendPerRequest`.

## Use

Used through `NotificationManager`, or call `PushNotification(users, message)` directly.

## Errors

Per-user failures are returned as failed `MessageResult` entries.

## Limitations

Expo receipts are not fetched. v8 keeps the 6.x payload behaviour (custom data crash MSG-60 fixed in 8.0.1).

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - MSG-60 notifications with custom data or files no longer crash; MSG-31 two devices of one user no longer crash the result map; MSG-61 results are paired with the right users and a failed batch fails every message of it.
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
