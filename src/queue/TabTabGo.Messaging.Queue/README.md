# TabTabGo.Messaging.Queue

The queue port (`IQueueManager`), `QueueManager` and `QueueException`.

## Install

```
dotnet add package TabTabGo.Messaging.Queue
```

## Register

Register a provider (`.AzureStorage`) as `IQueueManager`.

## Configure

None here.

## Use

```csharp
await queue.AddToQueue(new { Id = 1 }, "orders");
```

## Errors

`QueueException : MessageException : ApiException`, code `MESSAGING_QUEUE_SEND_FAILED`.

## Limitations

Fire-and-forget enqueue; no retry.

## Changelog

- **10.0.2** - requires `TabTabGo.Core` `[10.0.1, 11.0.0)` (security fixes in Core; see its release notes); raise any `Microsoft.Extensions.*` reference below 10.0.16 to 10.0.16; no API or behaviour change in Messaging.
- **10.0.0** - net10.0; `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
