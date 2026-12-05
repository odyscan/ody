using System.Globalization;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>Formats the line shown while a command runs, e.g. <c>⠴ scan… 12s</c>.</summary>
internal static class ReplActivityLine
{
    /// <summary>
    /// Renders the line. Seconds are truncated, so the count only goes up. The line is clipped to
    /// <paramref name="width"/>, because a wrapped line would leave pieces behind when redrawn.
    /// </summary>
    public static string Render(Spinner spinner, string label, int tick, TimeSpan elapsed, int width)
    {
        ArgumentNullException.ThrowIfNull(spinner);
        ArgumentNullException.ThrowIfNull(label);

        var frames = spinner.Frames;
        var seconds = ((int)elapsed.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        var line = $"{frames[tick % frames.Count]} {WithoutControlCharacters(label)}… {seconds}s";

        return line.Length <= width ? line : line[..Math.Max(width, 0)];
    }

    private static string WithoutControlCharacters(string label) =>
        label.Any(char.IsControl) ? new string([.. label.Where(c => !char.IsControl(c))]) : label;
}
