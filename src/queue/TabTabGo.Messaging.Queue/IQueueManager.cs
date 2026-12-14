using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TabTabGo.Messaging.Queue
{
    /// <summary>Adds messages to a queue.</summary>
    public interface IQueueManager
    {
        /// <summary>Serialises <paramref name="message"/> and adds it to the queue; throws <see cref="QueueException"/> on failure.</summary>
        Task AddToQueue<T>(T message, string queueName, CancellationToken cancellationToken = default);
    }
}
