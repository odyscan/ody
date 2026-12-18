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
    private static readonly Dictionary<string, AnsiColor> StandardByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = AnsiColor.Black,
        ["maroon"] = AnsiColor.Red,
        ["green"] = AnsiColor.Green,
        ["olive"] = AnsiColor.Yellow,
        ["navy"] = AnsiColor.Blue,
        ["purple"] = AnsiColor.Magenta,
        ["teal"] = AnsiColor.Cyan,
        ["silver"] = AnsiColor.White,
        ["grey"] = AnsiColor.BrightBlack,
        ["red"] = AnsiColor.BrightRed,
        ["lime"] = AnsiColor.BrightGreen,
        ["yellow"] = AnsiColor.BrightYellow,
        ["blue"] = AnsiColor.BrightBlue,
        ["fuchsia"] = AnsiColor.BrightMagenta,
        ["aqua"] = AnsiColor.BrightCyan,
        ["white"] = AnsiColor.BrightWhite,
    };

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

    /// <summary>Parses <c>#rrggbb</c> or a Spectre name of one of the 16 standard colors. Anything else is white.</summary>
    public static AnsiColor ToColor(string color)
    {
        var span = color.AsSpan().TrimStart('#');
        if (span.Length == 6 && uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            return AnsiColor.Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        return StandardByName.GetValueOrDefault(color, AnsiColor.White);
    }
}
