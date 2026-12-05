using Odyssey.ConsoleUi.Repl;

namespace Odyssey.OpenCli.Tests.Repl;

/// <summary>Replays a fixed list of lines, then returns null for end of input.</summary>
// copy: no shared test library references Odyssey.ConsoleUi; ConsoleUi.Tests has the same one
internal sealed class FakeReplInputSource(params string[] lines) : IReplInputSource
{
    private readonly Queue<string> _lines = new Queue<string>(lines);

    public int ReadCount { get; private set; }

    public ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReadCount++;
        return ValueTask.FromResult(_lines.Count > 0 ? _lines.Dequeue() : null);
    }
}
