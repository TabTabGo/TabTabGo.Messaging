using Microsoft.Extensions.Logging;

namespace TabTabGo.Messaging.TestKit;

/// <summary>An <see cref="ILogger{T}"/> that keeps every entry as text (formatted message plus the full exception text) for no-PII assertions.</summary>
public sealed class CapturingLogger<T> : ILogger<T>
{
    /// <summary>The captured entries, in order.</summary>
    public List<string> Entries { get; } = new();

    /// <summary>All entries joined, for a single Assert.DoesNotContain.</summary>
    public string Text => string.Join("\n", Entries);

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add($"{logLevel}: {formatter(state, exception)}" + (exception == null ? string.Empty : "\n" + exception));
}
