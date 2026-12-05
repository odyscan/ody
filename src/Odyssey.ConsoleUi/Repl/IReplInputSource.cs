namespace Odyssey.ConsoleUi.Repl;

/// <summary>Reads one REPL line. Tests swap in a fake.</summary>
internal interface IReplInputSource
{
    /// <summary>
    /// Returns the next line, or <c>null</c> on Ctrl-C, closed stdin or a cancelled token, which ends the
    /// loop.
    /// </summary>
    /// <param name="cancellationToken">Checked before each read. A read already waiting may not stop.</param>
    ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken);
}
