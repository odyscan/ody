using Odyssey.ConsoleUi.Theming;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Commands;

/// <summary>Prints the command reference, generated from a <see cref="CommandRegistry"/>.</summary>
internal static class ConsoleHelp
{
    /// <summary>Lists each command with its flags, then the editing keys.</summary>
    public static void Print(IAnsiConsole console, ConsoleTheme theme, CommandRegistry registry)
    {
        console.WriteLine();
        console.MarkupLine("  [dim]Commands:[/]");

        var width = registry.Commands.Count == 0
            ? 0
            : registry.Commands.Max(c => Label(c).Length);

        foreach (var command in registry.Commands)
        {
            var name = Label(command).PadRight(width);
            console.MarkupLine(
                $"    [{theme.CommandColor}]{Markup.Escape(name)}[/]   [dim]{Markup.Escape(command.Description)}[/]");

            foreach (var flag in command.Flags)
            {
                console.MarkupLine(
                    $"        [{theme.ParameterColor}]{Markup.Escape(flag.Flag)}[/] [dim]{Markup.Escape(flag.Hint)}[/]");
            }
        }

        console.WriteLine();
        console.MarkupLine("  [dim]While typing: [white]Tab[/] accepts · [white]↑ ↓[/] cycle · [white]Esc[/] dismiss[/]");
        console.WriteLine();
    }

    private static string Label(CommandDefinition command) =>
        command.Aliases.Count == 0 ? command.Name : $"{command.Name}, {string.Join(", ", command.Aliases)}";
}
