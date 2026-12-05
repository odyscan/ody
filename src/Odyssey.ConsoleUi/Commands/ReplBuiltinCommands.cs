namespace Odyssey.ConsoleUi.Commands;

/// <summary>
/// The verbs every REPL understands, as definitions a host merges into its <see cref="CommandRegistry"/>
/// so they complete and highlight as known. <see cref="Repl.ReplSession"/> runs them.
/// </summary>
internal static class ReplBuiltinCommands
{
    internal static CommandDefinition Help { get; } =
        new() { Name = "help", Aliases = ["?"], Description = "List the available commands" };

    internal static CommandDefinition Exit { get; } =
        new() { Name = "exit", Aliases = ["quit"], Description = "Leave the REPL" };

    /// <summary><c>help</c> (alias <c>?</c>) and <c>exit</c> (alias <c>quit</c>).</summary>
    public static IReadOnlyList<CommandDefinition> All { get; } = [Help, Exit];
}
