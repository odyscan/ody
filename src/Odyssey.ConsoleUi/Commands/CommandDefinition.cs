namespace Odyssey.ConsoleUi.Commands;

/// <summary>A command the REPL knows: its name, a one-line help description and its flags.</summary>
public sealed record CommandDefinition
{
    /// <summary>The name the user types. Nested commands use several words, e.g. <c>report show</c>.</summary>
    public required string Name { get; init; }

    public required string Description { get; init; }

    /// <summary>
    /// Other names for the command, e.g. <c>cls</c> for <c>clear</c>. They complete and highlight like the
    /// name, but help lists the command once.
    /// </summary>
    internal IReadOnlyList<string> Aliases { get; init; } = [];

    public IReadOnlyList<FlagDefinition> Flags { get; init; } = [];

    /// <summary>
    /// Flags a parent declares for every command below it, such as <c>--json</c> and <c>--help</c>. Known
    /// when typed, but not listed in help or completion.
    /// </summary>
    internal IReadOnlyList<FlagDefinition> GlobalFlags { get; init; } = [];

    internal bool Matches(string verb) =>
        Name.Equals(verb, StringComparison.OrdinalIgnoreCase)
        || Aliases.Contains(verb, StringComparer.OrdinalIgnoreCase);
}
