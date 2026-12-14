using System.Threading;
using System.Threading.Tasks;

namespace TabTabGo.Messaging;

/// <summary>Persistence of messages and their status, implemented by the host (optional for every client).</summary>
public interface IMessageService<TMessage> where TMessage : Message
{
    /// <summary>Stores a new message.</summary>
    Task<TMessage> Create(TMessage message, CancellationToken cancellationToken);
    /// <summary>Updates a stored message.</summary>
    Task<TMessage> Update(TMessage message, CancellationToken cancellationToken);
    /// <summary>Deletes a stored message.</summary>
    Task<TMessage> Delete(TMessage message, CancellationToken cancellationToken);
    /// <summary>Gets a message by its identifier.</summary>
    Task<TMessage> Get(string id, CancellationToken cancellationToken);
    /// <summary>Gets the messages that match the filter (the implementation loads them to evaluate it).</summary>
    Task<IEnumerable<TMessage>> Get(Func<TMessage, bool> filterQuery, CancellationToken cancellationToken);
    /// <summary>Records a status event of the message.</summary>
    Task<TMessage> UpdateStatus(MessageEvent messageEvent, TMessage message,
        CancellationToken cancellationToken = default);

    /// <summary>Tells whether a message with this identifier is stored.</summary>
    Task<bool> Exists(Guid id, CancellationToken cancellationToken);

    
}