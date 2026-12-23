namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// The activity running for the command on this async flow, if any. A command that writes to the
/// terminal directly instead of through the dispatch writers, such as a Spectre prompt, calls
/// <see cref="StopCurrent"/> first.
/// </summary>
internal static class ReplActivity
{
    private static readonly AsyncLocal<IReplActivity?> CurrentActivity = new();

    /// <summary>
    /// The activity for the running command, or <c>null</c>. Only the loop sets it, because the loop stops
    /// the activity it sees here.
    /// </summary>
    internal static IReplActivity? Current
    {
        get => CurrentActivity.Value;
        set => CurrentActivity.Value = value;
    }

    /// <summary>Stops the current activity, if any. Safe to call at any time.</summary>
    internal static void StopCurrent() => CurrentActivity.Value?.Stop();
}
