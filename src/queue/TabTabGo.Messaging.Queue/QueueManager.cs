using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;


namespace TabTabGo.Messaging.Queue
{
    public abstract class QueueManager : IQueueManager
    {
        public abstract Task AddToQueue<T>(T message, string queueName, CancellationToken cancellationToken = default);
    }
}
