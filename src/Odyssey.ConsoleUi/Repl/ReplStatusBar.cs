using Odyssey.ConsoleUi.Theming;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>
/// The status bar above the prompt: a rule, a line with hints on the left and a label on the right, and
/// another rule. It prints in normal flow before each read and is erased when the line is entered.
/// </summary>
internal static class ReplStatusBar
{
    private const char Escape = (char)27;
    private const int Rows = 3;
    private const int MinWidth = 24;
    private const int SegmentGap = 1;

    public static void Render(IAnsiConsole console, ConsoleTheme theme, string leftHints, string rightLabel)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(leftHints);
        ArgumentNullException.ThrowIfNull(rightLabel);

        var width = Math.Max(MinWidth, console.Profile.Width);
        var rule = new string('─', width);
        var (left, right, pad) = BuildStatusSegments(leftHints, rightLabel, width);

        console.MarkupLine($"[{theme.PanelLineColor}]{rule}[/]");
        console.MarkupLine(
            $" [{theme.DimTextColor}]{Markup.Escape(left)}[/]{new string(' ', pad)}[{theme.CommandColor}]{Markup.Escape(right)}[/]");
        console.MarkupLine($"[{theme.PanelLineColor}]{rule}[/]");
    }

    /// <summary>
    /// The codes that delete the bar once <paramref name="submitted"/> is entered under it: up over the prompt rows
    /// and the bar, delete the bar's rows so the prompt moves up, then back down. Empty when the bar may not be
    /// where it was drawn: after a resize, under <see cref="MinWidth"/>, or scrolled off the top.
    /// </summary>
    internal static string EraseAbove(string submitted, int promptWidth, int drawnWidth, (int Width, int Height) screen)
    {
        var rowWidth = Math.Max(1, screen.Width - promptWidth);
        var promptRows = submitted.ReplaceLineEndings("\n").Split('\n').Sum(line => PromptRows(line, rowWidth));
        var inPlace = drawnWidth == screen.Width && screen.Width >= MinWidth && promptRows + Rows < screen.Height;

        return inPlace ? $"{Escape}[{promptRows + Rows}A{Escape}[{Rows}M{Escape}[{promptRows}B\r" : string.Empty;
    }

    /// <summary>The prompt wraps <paramref name="rowWidth"/> columns in, and a line that ends a full row takes one more.</summary>
    private static int PromptRows(string line, int rowWidth) => (ConsoleText.DisplayWidth(line) / rowWidth) + 1;

    /// <summary>
    /// Lays out the status line within <paramref name="width"/>, keeping one column free on each side and
    /// truncating the right label when it does not fit. Widths are terminal columns, so wide glyphs fit.
    /// </summary>
    internal static (string Left, string Right, int Pad) BuildStatusSegments(string leftHints, string rightLabel, int width)
    {
        var usable = Math.Max(0, width - 2);
        var leftWidth = ConsoleText.DisplayWidth(leftHints);

        if (leftWidth >= usable)
        {
            return (ConsoleText.Truncate(leftHints, usable), string.Empty, 0);
        }

        var availableForRight = usable - leftWidth - SegmentGap;
        if (availableForRight <= 0)
        {
            return (leftHints, string.Empty, usable - leftWidth);
        }

        if (ConsoleText.DisplayWidth(rightLabel) > availableForRight)
        {
            return (leftHints, ConsoleText.Truncate(rightLabel, availableForRight), SegmentGap);
        }

        return (leftHints, rightLabel, usable - leftWidth - ConsoleText.DisplayWidth(rightLabel));
    }
}
