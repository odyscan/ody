using Odyssey.ConsoleUi.Theming;

namespace Odyssey.OpenCli.Repl;

/// <summary>The REPL's colours: prompt, syntax highlighting, status bar and banner.</summary>
internal static class ReplPalette
{
    public static ConsoleTheme Theme { get; } = new()
    {
        CommandColor = "#6ca8ff",
        ParameterColor = "#4ec9b0",
        DimTextColor = "#6b7a8c",
        PanelLineColor = "#3b4657",
    };
}
