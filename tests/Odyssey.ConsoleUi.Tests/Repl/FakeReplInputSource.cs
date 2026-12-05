using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests.Repl;

/// <summary>Replays a fixed list of lines, then returns null.</summary>
internal sealed class FakeReplInputSource(params string[] lines) : IReplInputSource
{
    private readonly Queue<string> _lines = new(lines);

    public int ReadCount { get; private set; }

    public ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReadCount++;
        return ValueTask.FromResult(_lines.Count > 0 ? _lines.Dequeue() : null);
    }
}
