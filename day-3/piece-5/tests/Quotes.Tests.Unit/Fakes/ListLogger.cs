using Microsoft.Extensions.Logging;

namespace Quotes.Tests.Unit.Fakes;

public sealed record LoggedEntry(LogLevel Level, EventId EventId, string Message);

/// <summary>
/// Records log calls. Hand-written rather than an NSubstitute mock: ILogger.Log is generic over an
/// internal state type, which makes Received(...) checks on it brittle.
/// </summary>
public sealed class ListLogger<T> : ILogger<T>
{
    public List<LoggedEntry> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
        Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add(new LoggedEntry(logLevel, eventId, formatter(state, exception)));
}
