using Odyssey.ConsoleUi.Commands;
using Odyssey.ConsoleUi.Theming;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests;

internal static class Sample
{
    /// <summary>A plain-text console backed by a writer.</summary>
    public static (IAnsiConsole Console, StringWriter Writer) Recording()
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
            Interactive = InteractionSupport.No,
        });
        console.Profile.Width = 200;
        return (console, writer);
    }

    public static ConsoleTheme Theme { get; } = new()
    {
        CommandColor = "#00d4ff",
        ParameterColor = "#f0a500",
        DimTextColor = "#5a7a96",
        PanelLineColor = "#1c2a38",
    };

    public static CommandRegistry Registry() =>
        new CommandRegistry()
            .Add(new CommandDefinition { Name = "status", Description = "Show status" })
            .Add(new CommandDefinition
            {
                Name = "login",
                Description = "Authenticate",
                Flags = [new FlagDefinition("--token", "<value>  access token")],
            })
            .Add(new CommandDefinition
            {
                Name = "discover",
                Description = "Build a catalog",
                Flags =
                [
                    new FlagDefinition("--path", "<dir>  root directory"),
                    new FlagDefinition("--types", "<list>  e.g. Api Sdk"),
                ],
            })
            .Add(new CommandDefinition
            {
                Name = "scan",
                Description = "Scan a codebase",
                Flags = [new FlagDefinition("--path", "<dir>  directory to scan")],
            });

    /// <summary>A registry with two-word commands such as <c>report show</c>.</summary>
    public static CommandRegistry NestedRegistry() =>
        new CommandRegistry()
            .Add(new CommandDefinition
            {
                Name = "discover",
                Description = "Build a catalog",
                Flags = [new FlagDefinition("--path", "<dir>  root directory")],
            })
            .Add(new CommandDefinition
            {
                Name = "report show",
                Description = "Show a report",
                Flags = [new FlagDefinition("--json", "emit JSON")],
            })
            .Add(new CommandDefinition { Name = "report list", Description = "List reports" })
            .Add(new CommandDefinition
            {
                Name = "details npm",
                Description = "npm package details",
                Flags = [new FlagDefinition("--version", "<ver>  specific version")],
            })
            .Add(new CommandDefinition { Name = "details nuget", Description = "NuGet package details" });
}
