using Odyssey.ConsoleUi.Rendering;
using Spectre.Console;

namespace Odyssey.OpenCli.Repl;

/// <summary>Renders the REPL welcome: the Odyssey logo, the version and a one-line hint.</summary>
internal static class ReplBanner
{
    private static readonly string[] Logo =
    [
        "  ▐▐▐▐▐     ▐▐▐▐▐     ▐▐▐▐▐",
        "  ▐▐▐▐▐     ▐▐▐▐▐     ▐▐▐▐▐",
        "  ▐▐▐▐▐     ▐▐▐▐▐     ▐▐▐▐▐",
        "  ▐▐▐▐▐      ▐▐▐▐     ▐▐▐▐▐",
        "  ▐▐▐▐▐▐▐     ▐▐▐    ▐▐▐▐▐▐",
        "   ▐▐▐▐▐▐▐▐▐▐   ▐▐▐▐▐▐▐▐▐▐",
        "     ▐▐▐▐▐▐▐▐   ▐▐▐▐▐▐▐",
    ];

    public const string ProductName = "Odyssey Open CLI";

    public static string VersionLabel { get; } =
        ConsoleVersion.FromAssembly(typeof(ReplBanner).Assembly, fallback: "0.0.0");

    public static void Render(IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(console);

        var accent = ReplPalette.Theme.CommandColor;
        var dim = ReplPalette.Theme.DimTextColor;

        console.WriteLine();
        foreach (var row in Logo)
        {
            console.MarkupLine($"[{accent}]{Markup.Escape(row)}[/]");
        }

        console.WriteLine();
        console.MarkupLine($"[{accent}]{ProductName} {Markup.Escape(VersionLabel)}[/]");
        console.MarkupLine(
            $"[{dim}]Type [/][{accent}]help[/][{dim}] for commands, "
            + $"[/][{accent}]cd <path>[/][{dim}] to set the workspace, "
            + $"[/][{accent}]exit[/][{dim}] to quit.[/]");
        console.WriteLine();
    }
}
