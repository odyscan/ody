namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Shows that a command is still running. The loop starts one activity per command and stops it when the
/// command finishes.
/// </summary>
public interface IReplActivityIndicator
{
    IReplActivity Start(string label);
}
