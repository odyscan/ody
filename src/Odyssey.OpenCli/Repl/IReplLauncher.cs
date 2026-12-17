namespace Odyssey.OpenCli.Repl;

/// <summary>
/// Starts the REPL. Passed only on an interactive host; without one, a bare <c>ody</c> prints tool status.
/// </summary>
internal interface IReplLauncher
{
    /// <summary>
    /// Runs the REPL and returns the process exit code. <paramref name="verbose"/> and <paramref name="noColor"/>
    /// carry a bare <c>ody --verbose</c> or <c>ody --no-color</c> into every line of the session.
    /// </summary>
    Task<int> LaunchAsync(bool verbose, bool noColor, CancellationToken cancellationToken);
}
