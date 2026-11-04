# TabTabGo.Messaging.Notification

The push port (`INotificationProvider`, `INotificationMessaging`) and `NotificationManager`, which groups recipients by
provider and calls each `INotificationProvider`.

## Install

```
dotnet add package TabTabGo.Messaging.Notification
```

## Register

```csharp
services.AddScoped<INotificationProvider, ExpoNotificationProvider>();
services.AddScoped<INotificationMessaging, NotificationManager>();
```

## Configure

None here; see the provider package.

## Use

```csharp
await manager.Notify(new MobileParticipant { Token = token, NotificationProvider = "Expo" }, "Body", "Title");
```

## Errors

`MessageException` with `NOTIFICATION_*` codes.

## Limitations

v8 keeps the 6.x behaviour of the manager; the known defect (MSG-53) is fixed in 8.0.1.

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - `Broadcast(string, string, ...)` is `[Obsolete]` (a deliberate patch-level warning: it has no recipients and always throws); MSG-53 and MSG-55 `NotificationManager` sends again (it returned `false` whenever there were recipients); no recipients throws `MESSAGING_NO_RECIPIENTS`.
