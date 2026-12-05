namespace Odyssey.ConsoleUi.Repl;

/// <summary>State kept across REPL lines: the optional workspace directory and the history.</summary>
public sealed class ReplSessionState
{
    /// <summary>Creates a session with no workspace, so <c>cd</c> and workspace forwarding are off.</summary>
    public ReplSessionState()
    {
    }

    /// <summary>Creates a session rooted at <paramref name="workspacePath"/>, with <c>cd</c> and workspace forwarding on.</summary>
    public ReplSessionState(string workspacePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        WorkspacePath = workspacePath;
    }

    /// <summary>
    /// The directory passed to commands that take the workspace option and omit it, or <c>null</c> with no
    /// workspace. <c>cd</c> changes it.
    /// </summary>
    public string? WorkspacePath { get; set; }

    internal bool HasWorkspace => !string.IsNullOrWhiteSpace(WorkspacePath);

    /// <summary>Lines entered this session, oldest first. Leaves out <c>exit</c>, <c>history</c> and lines that fail to parse.</summary>
    internal List<string> History { get; } = [];
}
