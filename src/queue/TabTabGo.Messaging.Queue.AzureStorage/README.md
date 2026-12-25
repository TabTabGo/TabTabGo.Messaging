# TabTabGo.Messaging.Queue.AzureStorage

`AzureStorageQueueManager` adds JSON messages to Azure Storage Queues (`Azure.Storage.Queues` 12.25). The payload is
`JsonConvert.SerializeObject(message)`, unchanged from 6.x (no Base64).

## Install

```
dotnet add package TabTabGo.Messaging.Queue.AzureStorage
```

## Register

```csharp
services.Configure<AzureStorageConfiguration>(configuration.GetSection("AzureStorage"));
services.AddSingleton<IQueueManager, AzureStorageQueueManager>();
```

## Configure

`AzureStorageConfiguration.ConnectionString` (from your secret store).

## Use

```csharp
await queue.AddToQueue(order, "orders", cancellationToken);
```

## Errors

Any failure (including a missing connection string) is thrown as `QueueException` with the original exception inside.

## Limitations

The queue client is created per call and message content is logged at Information (6.x behaviour; changed on v10).

## Changelog

- **8.0.0** - first release under the `TabTabGo.Messaging.*` ids (renamed from the 6.0.2203.306 ids; see the solution README for the migration tables).
  net8.0 only; depends on `TabTabGo.Core` `[8.0.1, 9.0.0)`. See the solution README for the migration table.
- **8.0.3** - requires `TabTabGo.Core` 8.1.0 or later (security fixes in Core, which refuses some PATCH requests 8.0.x accepted; read its release notes before upgrading); no API or behaviour change in Messaging.
