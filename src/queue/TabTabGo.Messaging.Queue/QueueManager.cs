using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;


namespace TabTabGo.Messaging.Queue
{
    /// <summary>Base class of the queue managers.</summary>
    public abstract class QueueManager : IQueueManager
    {
        /// <summary>Serialises <paramref name="message"/> and adds it to the queue; throws <see cref="QueueException"/> on failure.</summary>
        public abstract Task AddToQueue<T>(T message, string queueName, CancellationToken cancellationToken = default);
    }
}
