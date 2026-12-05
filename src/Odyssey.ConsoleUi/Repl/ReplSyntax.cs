using System.Globalization;
using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Parsing;
using Odyssey.ConsoleUi.Theming;
using PrettyPrompt.Highlighting;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// Highlights a partly typed line. Unknown words are red, so the user sees the problem before pressing
/// Enter.
/// </summary>
internal static class ReplSyntax
{
    public static IReadOnlyList<FormatSpan> Highlight(string text, CommandRegistry registry, ConsoleTheme theme)
    {
        var command = ToColor(theme.CommandColor);
        var parameter = ToColor(theme.ParameterColor);

        return [.. TypedLine.Read(text, registry).Words.Select(word => new FormatSpan(word.Start, word.Text.Length, word.Kind switch
        {
            TypedWordKind.Command => command,
            TypedWordKind.Flag => parameter,
            TypedWordKind.Value => AnsiColor.White,
            _ => AnsiColor.Red,
        }))];
    }

    /// <summary>Parses a <c>#rrggbb</c> colour. Anything else becomes white.</summary>
    public static AnsiColor ToColor(string hex)
    {
        var span = hex.AsSpan().TrimStart('#');
        if (span.Length == 6 && uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            return AnsiColor.Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        return AnsiColor.White;
    }
}
