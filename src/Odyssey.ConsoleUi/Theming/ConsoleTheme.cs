namespace Odyssey.ConsoleUi.Theming;

/// <summary>
/// The colours of the console UI: a Spectre name of one of the 16 standard colors such as <c>teal</c>, whose shade
/// the terminal's palette picks, or a hex string such as <c>#00d4ff</c>.
/// </summary>
public sealed record ConsoleTheme
{
    /// <summary>Commands and the main accent, such as the prompt glyph.</summary>
    public required string CommandColor { get; init; }

    /// <summary>Flags.</summary>
    public required string ParameterColor { get; init; }

    /// <summary>Secondary text such as hints and labels.</summary>
    public required string DimTextColor { get; init; }

    /// <summary>Panel borders and rules.</summary>
    public required string PanelLineColor { get; init; }
}
