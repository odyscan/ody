using System.Globalization;
using Odyssey.ConsoleUi.Commands;

namespace Odyssey.ConsoleUi.Parsing;

/// <summary>A typed REPL line read against the registry. The longest registered name wins.</summary>
/// <param name="Words">The line's words in order, each with the kind it is highlighted as.</param>
/// <param name="Command">The command the leading words name, or <c>null</c>.</param>
/// <param name="CommandWordCount">How many leading words name <paramref name="Command"/>; 0 if none.</param>
public sealed record TypedLine(IReadOnlyList<TypedWord> Words, CommandDefinition? Command, int CommandWordCount)
{
    public static TypedLine Read(string text, CommandRegistry registry)
    {
        var words = Split(text ?? string.Empty);
        var texts = words.Select(word => word.Text).ToArray();
        var commandWords = LongestPrefix(texts, stem => registry.TryGet(stem, out _));
        registry.TryGet(string.Join(' ', texts.Take(commandWords)), out var command);
        var nameWords = commandWords > 0
            ? commandWords
            : LongestPrefix(texts, stem => registry.Names.Any(name => name.StartsWith(stem + ' ', StringComparison.OrdinalIgnoreCase)));
        FlagDefinition[]? flags = commandWords > 0 ? [.. command.Flags, .. command.GlobalFlags] : null;

        TypedWordKind Classify(int index, string word) =>
            index < nameWords ? TypedWordKind.Command
            : commandWords == 0 && index == nameWords ? TypedWordKind.Unknown
            : ClassifyArgument(word, flags);

        TypedWord[] read = [.. words.Select((word, index) => new TypedWord(word.Start, word.Text, Classify(index, word.Text)))];
        return new TypedLine(read, commandWords == 0 ? null : command, commandWords);
    }

    /// <summary>
    /// Reads a word after the command name. <paramref name="flags"/> is <c>null</c> after an unknown command,
    /// where flags are not judged.
    /// </summary>
    private static TypedWordKind ClassifyArgument(string word, FlagDefinition[]? flags)
    {
        if (!word.StartsWith('-') || double.TryParse(word, CultureInfo.InvariantCulture, out _))
        {
            return TypedWordKind.Value;
        }

        if (flags is null)
        {
            return TypedWordKind.Flag;
        }

        return flags.Any(flag => flag.Matches(word)) ? TypedWordKind.Flag : TypedWordKind.Unknown;
    }

    /// <summary>The most leading words, joined by spaces, that <paramref name="matches"/> accepts; 0 when none.</summary>
    private static int LongestPrefix(string[] words, Func<string, bool> matches)
    {
        for (var count = words.Length; count >= 1; count--)
        {
            if (matches(string.Join(' ', words.Take(count))))
            {
                return count;
            }
        }

        return 0;
    }

    private static (int Start, string Text)[] Split(string text)
    {
        var words = new List<(int, string)>();
        var start = 0;
        foreach (var word in text.Split(' '))
        {
            if (word.Length > 0)
            {
                words.Add((start, word));
            }

            start += word.Length + 1;
        }

        return [.. words];
    }
}
