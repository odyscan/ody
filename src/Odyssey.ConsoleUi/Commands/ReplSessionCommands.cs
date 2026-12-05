namespace Odyssey.ConsoleUi.Commands;

/// <summary>
/// The session verbs <see cref="Repl.ReplSession"/> runs on top of <see cref="ReplBuiltinCommands"/>. The
/// loop matches on these definitions, so what completes is what runs.
/// </summary>
internal static class ReplSessionCommands
{
    internal static CommandDefinition History { get; } =
        new() { Name = "history", Description = "Show the commands entered this session" };

    internal static CommandDefinition Clear { get; } =
        new() { Name = "clear", Aliases = ["cls"], Description = "Clear the screen" };

    /// <summary><c>history</c> and <c>clear</c> (alias <c>cls</c>), offered by every host.</summary>
    public static IReadOnlyList<CommandDefinition> Common { get; } = [History, Clear];

    /// <summary><c>cd</c>, offered only when the session tracks a workspace directory.</summary>
    public static CommandDefinition ChangeDirectory { get; } =
        new() { Name = "cd", Description = "Set the workspace directory for later commands" };
}
