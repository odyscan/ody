using Odyssey.ConsoleUi.Commands;

namespace Odyssey.ConsoleUi.Parsing;

/// <summary>
/// Suggests completions for a partly typed REPL line: command names first, then the values the command's
/// argument can take and its unused flags.
/// </summary>
internal sealed class CompletionSuggester(CommandRegistry registry)
{
    /// <summary>
    /// Completes the command name while it is being typed, and the command's argument values and unused flags
    /// once the caret has moved past it. The longest matching name wins, so <c>report show</c> is one command.
    /// </summary>
    public CompletionResult Complete(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return CompletionResult.None;
        }

        var trimmed = input.TrimStart();
        var hasTrailingSpace = trimmed[^1] == ' ';
        var line = TypedLine.Read(trimmed, registry);
        var tokens = line.Words.Select(word => word.Text).ToArray();

        var caretPastCommand = hasTrailingSpace || tokens.Length > line.CommandWordCount;
        if (line.Command is { } command && caretPastCommand)
        {
            var rest = tokens.Skip(line.CommandWordCount).ToArray();
            var prefix = hasTrailingSpace || rest.Length == 0 ? string.Empty : rest[^1];
            return new CompletionResult(CompletionKind.Flag, command, [.. PastTheCommand(command, rest, prefix)]);
        }

        var stem = string.Join(' ', tokens);
        var names = registry.Names
            .Where(c => c.StartsWith(stem, StringComparison.OrdinalIgnoreCase)
                     && !c.Equals(stem, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        return new CompletionResult(CompletionKind.CommandName, null, names);
    }

    private IEnumerable<string> PastTheCommand(CommandDefinition command, string[] typed, string prefix)
    {
        var isFirstWord = typed.Length == (prefix.Length == 0 ? 0 : 1);
        var values = isFirstWord
            ? registry.ArgumentValues(command.Name).Where(value => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            : [];
        var flags = command.Flags
            .Where(flag => flag.Flag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !typed.Any(flag.Matches))
            .Select(flag => flag.Flag);
        return values.Concat(flags).Select(word => $"{command.Name} {word}");
    }

    public string[] Suggest(string input) => [.. Complete(input).Suggestions];
}
