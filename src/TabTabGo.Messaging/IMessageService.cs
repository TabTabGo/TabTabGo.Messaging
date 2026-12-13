using System.Threading;
using System.Threading.Tasks;

namespace TabTabGo.Messaging;

public interface IMessageService<TMessage> where TMessage : Message
{
    Task<TMessage> Create(TMessage message, CancellationToken cancellationToken);
    Task<TMessage> Update(TMessage message, CancellationToken cancellationToken);
    Task<TMessage> Delete(TMessage message, CancellationToken cancellationToken);
    Task<TMessage> Get(string id, CancellationToken cancellationToken);
    Task<IEnumerable<TMessage>> Get(Func<TMessage, bool> filterQuery, CancellationToken cancellationToken);
    Task<TMessage> UpdateStatus(MessageEvent messageEvent, TMessage message,
        CancellationToken cancellationToken = default);

    Task<bool> Exists(Guid id, CancellationToken cancellationToken);

    
}