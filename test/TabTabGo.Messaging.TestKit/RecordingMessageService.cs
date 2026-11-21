using TabTabGo.Messaging.Enums;
using TabTabGo.Messaging.Models;

namespace TabTabGo.Messaging.TestKit;

/// <summary>An <see cref="IMessageService{TMessage}"/> that records the status events it receives.</summary>
public sealed class RecordingMessageService<TMessage> : IMessageService<TMessage> where TMessage : Message
{
    /// <summary>The status events recorded through <c>UpdateStatus</c>, in order.</summary>
    public List<MessageEvent> Events { get; } = new();

    /// <summary>The cancellation token each status event was recorded with, in order.</summary>
    public List<CancellationToken> StatusTokens { get; } = new();

    /// <summary>When set, <c>UpdateStatus</c> throws for the events it returns true for (after recording the call).</summary>
    public Func<MessageEvent, bool>? ThrowOn { get; set; }

    /// <summary>The value <c>Exists</c> returns (a message that is already stored).</summary>
    public bool Stored { get; set; }

    /// <summary>How many times <c>Create</c> was called.</summary>
    public int Creates { get; private set; }

    /// <inheritdoc />
    public Task<TMessage> UpdateStatus(MessageEvent messageEvent, TMessage message, CancellationToken cancellationToken = default)
    {
        Events.Add(messageEvent);
        StatusTokens.Add(cancellationToken);
        if (ThrowOn?.Invoke(messageEvent) == true)
        {
            throw new InvalidOperationException("status store down");
        }

        return Task.FromResult(message);
    }

    /// <inheritdoc />
    public Task<TMessage> Create(TMessage message, CancellationToken cancellationToken)
    {
        Creates++;
        return Task.FromResult(message);
    }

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
    public Task<bool> Exists(Guid id, CancellationToken cancellationToken) => Task.FromResult(Stored);
}

/// <summary>A readable-only stream that returns at most <c>chunk</c> bytes per read and cannot seek.</summary>
public sealed class NonSeekableStream : Stream
{
    private readonly byte[] _data;
    private readonly int _chunk;
    private int _position;

    /// <summary>Creates the stream over <paramref name="data"/>.</summary>
    public NonSeekableStream(byte[] data, int chunk = int.MaxValue)
    {
        _data = data;
        _chunk = chunk;
    }

    /// <inheritdoc />
    public override bool CanRead => true;
    /// <inheritdoc />
    public override bool CanSeek => false;
    /// <inheritdoc />
    public override bool CanWrite => false;
    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();
    /// <inheritdoc />
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = Math.Min(Math.Min(count, _chunk), _data.Length - _position);
        Array.Copy(_data, _position, buffer, offset, n);
        _position += n;
        return n;
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();
    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
