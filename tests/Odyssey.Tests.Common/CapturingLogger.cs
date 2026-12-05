using Microsoft.Extensions.Logging;

namespace Odyssey.Tests.Common;

/// <summary>
/// An <see cref="ILogger"/> that records every entry, so a test can assert a component logged before
/// falling back.
/// </summary>
public class CapturingLogger : ILogger
{
    public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

    public IReadOnlyList<string> Warnings => Messages(LogLevel.Warning);

    public IReadOnlyList<string> Infos => Messages(LogLevel.Information);

    public IReadOnlyList<string> Debugs => Messages(LogLevel.Debug);

    public IReadOnlyList<string> Messages(LogLevel level)
        => [.. Entries.Where(e => e.Level == level).Select(e => e.Message)];

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
        => Entries.Add((logLevel, formatter(state, exception), exception));

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();
        public void Dispose() { }
    }
}

public sealed class CapturingLogger<T> : CapturingLogger, ILogger<T>;
