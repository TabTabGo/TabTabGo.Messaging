# TabTabGo.Messaging.Queue.AzureStorage

`AzureStorageQueueManager` adds messages to Azure Storage queues. The payload is `JsonConvert.SerializeObject(message)` (the 6.x wire format, no Base64). It keeps one client per queue name and creates the queue once.

## Install

```
dotnet add package TabTabGo.Messaging.Queue.AzureStorage
```


## Register

```csharp
services.AddTabTabGoAzureStorageQueue(configuration.GetSection("AzureStorage"));      // connection string
services.AddTabTabGoAzureStorageQueue(new QueueServiceClient(uri, new DefaultAzureCredential())); // managed identity
```

## Configure

`AzureStorageConfiguration.ConnectionString` (from your secret store; required for the options overloads).

## Use

```csharp
await queue.AddToQueue(new { OrderId = 7 }, "orders");
```

## Errors

Any failure is a `QueueException` (`MESSAGING_QUEUE_SEND_FAILED`, 502); a blank queue name throws `ArgumentException`. The log carries the queue name and sizes, never the payload.

## Limitations

Registering by type (`AddSingleton<IQueueManager, AzureStorageQueueManager>()`) always resolves the one public (options) constructor, as on 8.x. For a host-built client use `AddTabTabGoAzureStorageQueue(services, client)` or `AzureStorageQueueManager.Create(client, logger)`.
No retry; a failed queue creation is retried on the next call.

## Changelog

- **11.0.2** - requires `TabTabGo.Core` `[11.0.1, 12.0.0)` (security fixes in Core; see its release notes); no API or behaviour change in Messaging.
- **11.0.0** - net11.0; `TabTabGo.Core` `[11.0.0, 12.0.0)`; Microsoft.Extensions 11.0.0. No API change relative to 10.0.0.
- **10.0.0** - net10.0 line: `TabTabGo.Core` `[10.0.0, 11.0.0)`; see the solution README (section 4) for the migration table of this release.
- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.

The queue is created once per queue name; the create call is shared by every caller and is not tied to the first caller's cancellation token (each caller waits for it with its own). A failed create is not cached.
