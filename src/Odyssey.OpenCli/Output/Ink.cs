using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Output;

/// <summary>
/// The style for each meaning output colors, from the 16 standard ANSI colors (normal, not bright) so the terminal
/// theme picks the shade. <see cref="Markup"/> styles stdout through Spectre; <see cref="Ansi"/> styles a raw
/// stderr line. Each pair must render the same, which a test checks.
/// </summary>
internal sealed record Ink(string Markup, string Sgr)
{
    private const char Escape = (char)27;

    public static readonly Ink Critical = new("bold maroon", "1;31");
    public static readonly Ink Warning = new("olive", "33");
    public static readonly Ink Error = new("maroon", "31");
    public static readonly Ink Good = new("green", "32");
    public static readonly Ink Dim = new("dim", "2");

    /// <summary>The ink for a severity word: Medium has none, so it prints in the terminal's normal color.</summary>
    public static Ink? For(Severity severity) => severity switch
    {
        Severity.Critical => Critical,
        Severity.High => Warning,
        Severity.Low => Dim,
        _ => null,
    };

    /// <summary><paramref name="text"/> as escaped Spectre markup in this ink.</summary>
    public string Mark(string text) => $"[{Markup}]{Spectre.Console.Markup.Escape(text)}[/]";

    /// <summary><paramref name="text"/> wrapped in this ink's ANSI codes.</summary>
    public string Ansi(string text) => $"{Escape}[{Sgr}m{text}{Escape}[0m";
}
