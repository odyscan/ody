namespace Odyssey.ConsoleUi.Repl;

/// <summary>One running command's activity.</summary>
public interface IReplActivity
{
    /// <summary>
    /// Removes the indicator. Must be safe to call more than once and from any thread: the first output
    /// byte, a prompt and the loop all call it.
    /// </summary>
    void Stop();
}
