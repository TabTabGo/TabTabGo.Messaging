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

`MessageException` with `MESSAGING_NO_RECIPIENTS` (400), `NOTIFICATION_PROVIDERS_NOT_FOUND` (503) or `NOTIFICATION_FAILED` (502, with the number of failed devices). Status events: `Draft`, then `Sent` or `Fail`.

## Limitations

`Notify` and `Broadcast` return `true` when at least one device accepted the notification and throw otherwise; recipients that are not devices with a token are skipped; `UpdateMessage` throws `NotSupportedException`; no retry.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.1** - `Broadcast(string, string, ...)` is `[Obsolete]` (a deliberate patch-level warning: it has no recipients and always throws); MSG-53 and MSG-55 `NotificationManager` sends again (it returned `false` whenever there were recipients); no recipients throws `MESSAGING_NO_RECIPIENTS`.
