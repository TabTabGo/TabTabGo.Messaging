using System.Threading;
using System.Threading.Tasks;

namespace TabTabGo.Messaging;

/// <summary>A messaging channel. Sends return true on success and throw <see cref="Exceptions.MessageException"/> on failure.</summary>
public interface IMessageClient<in TMessage> where TMessage : Message
{
    /// <summary>Sends the message; status events are recorded only when <paramref name="saveMessage"/> is true.</summary>
    Task<bool> Broadcast(TMessage message, bool saveMessage = true,
        CancellationToken cancellationToken = default);

    /// <summary>Sends the message and records its status events when a message service is registered.</summary>
    Task<bool> SendMessage(TMessage message, CancellationToken cancellationToken = default);

    /// <summary>Not supported by any provider: a delivered message cannot be edited.</summary>
    Task<bool> UpdateMessage(Guid messageId, TMessage message,
        CancellationToken cancellationToken = default);
}