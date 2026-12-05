using Odyssey.ConsoleUi.Commands;

namespace Odyssey.ConsoleUi.Parsing;

/// <summary>
/// Suggests completions for a partly typed REPL line: command names first, then the command's unused flags.
/// </summary>
internal sealed class CompletionSuggester(CommandRegistry registry)
{
    /// <summary>
    /// Completes the command name while it is being typed, and the command's unused flags once the caret
    /// has moved past it. The longest matching name wins, so <c>report show</c> is one command.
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
            if (command.Flags.Count == 0)
            {
                return CompletionResult.None;
            }

            var rest = tokens.Skip(line.CommandWordCount).ToArray();
            var flagPrefix = hasTrailingSpace ? string.Empty : (rest.Length >= 1 ? rest[^1] : string.Empty);

            var flags = command.Flags
                .Where(f => f.Flag.StartsWith(flagPrefix, StringComparison.OrdinalIgnoreCase)
                         && !rest.Any(f.Matches))
                .Select(f => $"{command.Name} {f.Flag}")
                .ToArray();

            return new CompletionResult(CompletionKind.Flag, command, flags);
        }

        var stem = string.Join(' ', tokens);
        var names = registry.Names
            .Where(c => c.StartsWith(stem, StringComparison.OrdinalIgnoreCase)
                     && !c.Equals(stem, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        return new CompletionResult(CompletionKind.CommandName, null, names);
    }

    public string[] Suggest(string input) => [.. Complete(input).Suggestions];
}
