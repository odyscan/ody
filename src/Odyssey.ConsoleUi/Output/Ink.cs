using Spectre.Console;

namespace Odyssey.ConsoleUi.Output;

/// <summary>
/// The style for each meaning output colors, from the 16 standard ANSI colors (normal, not bright) so the terminal
/// theme picks the shade. <see cref="Style"/> styles stdout through Spectre; <see cref="AnsiCode"/> styles a raw
/// stderr line. Each pair must render the same, which a test checks.
/// </summary>
public sealed record Ink(Style Style, string AnsiCode)
{
    private const char Escape = (char)27;

    public static readonly Ink Critical = new(new Style(Color.Maroon, decoration: Decoration.Bold), "1;31");
    public static readonly Ink Warning = new(new Style(Color.Olive), "33");
    public static readonly Ink Error = new(new Style(Color.Maroon), "31");
    public static readonly Ink Good = new(new Style(Color.Green), "32");
    public static readonly Ink Dim = new(new Style(decoration: Decoration.Dim), "2");
    public static readonly Ink Accent = new(new Style(Color.Teal), "36");
    public static readonly Ink Strong = new(new Style(decoration: Decoration.Bold), "1");

    /// <summary>
    /// <paramref name="ink"/>'s style when <paramref name="color"/> is on, else plain: Spectre's plain console
    /// resets the terminal's colors for any other style.
    /// </summary>
    public static Style StyleFor(Ink? ink, bool color) => color && ink is not null ? ink.Style : Style.Plain;

    /// <summary><paramref name="text"/> wrapped in this ink's ANSI codes.</summary>
    public string Ansi(string text) => $"{Escape}[{AnsiCode}m{text}{Escape}[0m";
}
