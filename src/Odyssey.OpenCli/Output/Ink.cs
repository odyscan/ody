using Odyssey.Reporting.Models;
using Spectre.Console;

namespace Odyssey.OpenCli.Output;

/// <summary>
/// The style for each meaning output colors, from the 16 standard ANSI colors (normal, not bright) so the terminal
/// theme picks the shade. <see cref="Style"/> styles stdout through Spectre; <see cref="AnsiCode"/> styles a raw
/// stderr line. Each pair must render the same, which a test checks.
/// </summary>
internal sealed record Ink(Style Style, string AnsiCode)
{
    private const char Escape = (char)27;

    public static readonly Ink Critical = new(new Style(Color.Maroon, decoration: Decoration.Bold), "1;31");
    public static readonly Ink Warning = new(new Style(Color.Olive), "33");
    public static readonly Ink Error = new(new Style(Color.Maroon), "31");
    public static readonly Ink Good = new(new Style(Color.Green), "32");
    public static readonly Ink Dim = new(new Style(decoration: Decoration.Dim), "2");

    /// <summary>The ink for a severity word: Medium has none, so it prints in the terminal's normal color.</summary>
    public static Ink? For(Severity severity) => severity switch
    {
        Severity.Critical => Critical,
        Severity.High => Warning,
        Severity.Low => Dim,
        _ => null,
    };

    /// <summary><paramref name="text"/> wrapped in this ink's ANSI codes.</summary>
    public string Ansi(string text) => $"{Escape}[{AnsiCode}m{text}{Escape}[0m";
}
