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

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
