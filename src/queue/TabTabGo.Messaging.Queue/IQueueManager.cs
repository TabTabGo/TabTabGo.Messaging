using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TabTabGo.Messaging.Queue
{
    public interface IQueueManager
    {
        Task AddToQueue<T>(T message, string queueName, CancellationToken cancellationToken = default);
    }
}
