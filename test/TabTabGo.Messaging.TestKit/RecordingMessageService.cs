using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.TestKit;

/// <summary>An <see cref="IMessageService{TMessage}"/> that records the status events it receives.</summary>
public sealed class RecordingMessageService<TMessage> : IMessageService<TMessage> where TMessage : Message
{
    /// <summary>The status events recorded through <c>UpdateStatus</c>, in order.</summary>
    public List<MessageEvent> Events { get; } = new();

    /// <inheritdoc />
    public Task<TMessage> UpdateStatus(MessageEvent messageEvent, TMessage message, CancellationToken cancellationToken = default)
    {
        Events.Add(messageEvent);
        return Task.FromResult(message);
    }

    /// <inheritdoc />
    public Task<TMessage> Create(TMessage message, CancellationToken cancellationToken) => Task.FromResult(message);

    /// <inheritdoc />
    public Task<TMessage> Update(TMessage message, CancellationToken cancellationToken) => Task.FromResult(message);

    /// <inheritdoc />
    public Task<TMessage> Delete(TMessage message, CancellationToken cancellationToken) => Task.FromResult(message);

    /// <inheritdoc />
    public Task<TMessage> Get(string id, CancellationToken cancellationToken) => Task.FromResult<TMessage>(null!);

    /// <inheritdoc />
    public Task<IEnumerable<TMessage>> Get(Func<TMessage, bool> filterQuery, CancellationToken cancellationToken) =>
        Task.FromResult<IEnumerable<TMessage>>(Array.Empty<TMessage>());

    /// <inheritdoc />
    public Task<bool> Exists(Guid id, CancellationToken cancellationToken) => Task.FromResult(false);
}
