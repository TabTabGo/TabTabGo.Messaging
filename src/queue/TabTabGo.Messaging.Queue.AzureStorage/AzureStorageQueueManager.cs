using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TTG.Core;
using TabTabGo.Messaging.Queue;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Azure.Storage; // Namespace for CloudConfigurationManager
using Azure.Storage.Queues;
using LogLevel = Microsoft.Extensions.Logging.LogLevel; // Namespace for Queue storage types

namespace TabTabGo.Messaging.Queue.AzureStorage
{
    public class AzureStorageQueueManager : QueueManager
    {
        private AzureStorageConfiguration Configuration { get; set; }
        private ILogger<AzureStorageQueueManager> _logger;
        public AzureStorageQueueManager(IOptions<AzureStorageConfiguration> configuration,  ILogger<AzureStorageQueueManager> logger)
        {
            Configuration = configuration.Value;
            _logger = logger;
        }
        public override async Task AddToQueue<T>(T message, string queueName, CancellationToken cancellationToken = default)
        {
            try
            {
                // Retrieve storage account from connection string.
                if (Configuration == null || string.IsNullOrEmpty(Configuration.ConnectionString))
                {
                    throw new Exception(string.Format("Configuration {0} is missing from the config file", "AzureStorageConnection"));
                }
                
                // Get queue... create if does not exist.
                //TODO Put back TTGLog once the issue is sorted
                //TTGLog.Log(TTG.Core.LogLevel.Info, "AzureQueueManager", "Adding message " + message.ToString() + " to queue " + queueName);
                _logger.Log(LogLevel.Information, "Adding message " + message.ToString() + " to queue " + queueName);
                var queueClient = new QueueClient(Configuration.ConnectionString, queueName);
                await queueClient.CreateIfNotExistsAsync(new Dictionary<string, string>(), cancellationToken);
                if (queueClient.Exists(cancellationToken))
                {
                    await queueClient.SendMessageAsync(JsonConvert.SerializeObject(message), cancellationToken);
                }
                _logger.Log(LogLevel.Information, "Message " + message.ToString() + "added to queue " + queueName);
                //TTGLog.Log(TTG.Core.LogLevel.Info, "AzureQueueManager", "Message " + message.ToString() + " added to queue " + queueName);
            }
            catch (Exception ex)
            {
                throw new TTGException("Failed to add message to " + queueName + " queue", ex);
            }
        }
    }
}
