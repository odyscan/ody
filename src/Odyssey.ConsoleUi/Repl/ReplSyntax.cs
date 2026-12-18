using System.Globalization;
using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Parsing;
using Odyssey.ConsoleUi.Theming;
using PrettyPrompt.Highlighting;
using Spectre.Console;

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

    private static readonly AnsiColor[] StandardInAnsiOrder =
    [
        AnsiColor.Black, AnsiColor.Red, AnsiColor.Green, AnsiColor.Yellow,
        AnsiColor.Blue, AnsiColor.Magenta, AnsiColor.Cyan, AnsiColor.White,
        AnsiColor.BrightBlack, AnsiColor.BrightRed, AnsiColor.BrightGreen, AnsiColor.BrightYellow,
        AnsiColor.BrightBlue, AnsiColor.BrightMagenta, AnsiColor.BrightCyan, AnsiColor.BrightWhite,
    ];

    /// <summary>
    /// Parses a <c>#rrggbb</c> colour, or a Spectre name of one of the 16 standard colors such as <c>teal</c>,
    /// which the terminal theme shades. Anything else becomes white.
    /// </summary>
    public static AnsiColor ToColor(string color)
    {
        var span = color.AsSpan().TrimStart('#');
        if (span.Length == 6 && uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            return AnsiColor.Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        var number = Style.TryParse(color, out var style)
            ? Enumerable.Range(0, StandardInAnsiOrder.Length).FirstOrDefault(i => Color.FromInt32(i) == style!.Foreground, -1)
            : -1;
        return number >= 0 ? StandardInAnsiOrder[number] : AnsiColor.White;
    }
}
