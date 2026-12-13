using System.Threading;
using System.Threading.Tasks;

namespace TabTabGo.Messaging;

public interface IMessageClient<in TMessage> where TMessage : Message
{
    Task<bool> Broadcast(TMessage message, bool saveMessage = true,
        CancellationToken cancellationToken = default);

    Task<bool> SendMessage(TMessage message, CancellationToken cancellationToken = default);

    Task<bool> UpdateMessage(Guid messageId, TMessage message,
        CancellationToken cancellationToken = default);
}