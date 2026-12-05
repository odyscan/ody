using System.Text;

namespace Odyssey.ConsoleUi.Parsing;

/// <summary>
/// Splits a command line into arguments like a shell: whitespace separates them, and single or double
/// quotes keep spaces inside one argument. Empty quotes add nothing, not an empty argument.
/// </summary>
internal static class ArgTokenizer
{
    public static string[] Split(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return [];
        }

        var tokens = new List<string>();
        var current = new StringBuilder();
        var quote = '\0';

        foreach (var c in line)
        {
            quote = Consume(c, quote, current, tokens);
        }

        Flush(current, tokens);
        return [.. tokens];
    }

    /// <summary>Handles one character. Returns the quote still open, or <c>'\0'</c> when none is.</summary>
    private static char Consume(char c, char quote, StringBuilder current, List<string> tokens)
    {
        if (quote != '\0')
        {
            if (c == quote)
            {
                return '\0';
            }

            current.Append(c);
            return quote;
        }

        if (c is '"' or '\'')
        {
            return c;
        }

        if (char.IsWhiteSpace(c))
        {
            Flush(current, tokens);
        }
        else
        {
            current.Append(c);
        }

        return '\0';
    }

    private static void Flush(StringBuilder current, List<string> tokens)
    {
        if (current.Length == 0)
        {
            return;
        }

        tokens.Add(current.ToString());
        current.Clear();
    }
}
