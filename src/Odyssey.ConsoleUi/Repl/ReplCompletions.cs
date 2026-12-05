using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Parsing;
using PrettyPrompt.Completion;
using PrettyPrompt.Documents;
using PrettyPrompt.Highlighting;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Turns <see cref="CompletionSuggester"/> suggestions into PrettyPrompt completion items, each with the
/// command or flag description.
/// </summary>
internal static class ReplCompletions
{
    /// <summary>The span a completion replaces: the word that ends at the caret.</summary>
    public static TextSpan SpanToReplace(string text, int caret)
    {
        var (start, length) = WordBounds(text, caret);
        return new TextSpan(start, length);
    }

    public static IReadOnlyList<CompletionItem> Items(
        string text, int caret, CommandRegistry registry, CompletionSuggester suggester)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        var upToCaret = text[..caret];

        var completion = suggester.Complete(upToCaret);
        if (completion.Suggestions.Count == 0)
        {
            return [];
        }

        var replacingLaterWord = upToCaret.TrimStart().Contains(' ');

        var items = new List<CompletionItem>(completion.Suggestions.Count);
        foreach (var suggestion in completion.Suggestions)
        {
            var replacement = replacingLaterWord ? suggestion[(suggestion.LastIndexOf(' ') + 1)..] : suggestion;
            var description = DescribeFor(registry, completion, suggestion, replacement);

            items.Add(new CompletionItem(
                replacementText: replacement,
                displayText: new FormattedString(replacement),
                filterText: replacement,
                getExtendedDescription: _ => Task.FromResult(new FormattedString(description))));
        }

        return items;
    }

    private static string DescribeFor(
        CommandRegistry registry, CompletionResult completion, string suggestion, string replacement)
    {
        if (completion.Kind == CompletionKind.Flag)
        {
            if (completion.Command is not null)
            {
                foreach (var flagDef in completion.Command.Flags)
                {
                    if (flagDef.Flag.Equals(replacement, StringComparison.OrdinalIgnoreCase))
                    {
                        return flagDef.Hint;
                    }
                }
            }

            return string.Empty;
        }

        return registry.TryGet(suggestion, out var command) ? command.Description : string.Empty;
    }

    private static (int Start, int Length) WordBounds(string text, int caret)
    {
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        if (caret == 0)
        {
            return (0, 0);
        }

        var start = text.LastIndexOf(' ', caret - 1) + 1;
        return (start, caret - start);
    }
}
