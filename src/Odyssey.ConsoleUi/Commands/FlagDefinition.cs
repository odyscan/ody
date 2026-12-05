namespace Odyssey.ConsoleUi.Commands;

/// <summary>A flag a command accepts, and the hint shown next to it in help and completion.</summary>
/// <param name="Flag">The flag with its leading dashes, e.g. <c>--path</c>.</param>
/// <param name="Hint">What the flag does and the value it takes.</param>
public sealed record FlagDefinition(string Flag, string Hint)
{
    /// <summary>Other names for the flag (e.g. <c>-p</c> for <c>--path</c>). Help and completion show only <see cref="Flag"/>.</summary>
    internal IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>
    /// True when <paramref name="token"/> is this flag or an alias, alone or with a value attached the way
    /// System.CommandLine accepts it (<c>--path=.</c>, <c>-p:.</c>).
    /// </summary>
    internal bool Matches(string token)
    {
        var name = token.Split(['=', ':'], 2)[0];
        return Flag.Equals(name, StringComparison.OrdinalIgnoreCase)
            || Aliases.Contains(name, StringComparer.OrdinalIgnoreCase);
    }
}
