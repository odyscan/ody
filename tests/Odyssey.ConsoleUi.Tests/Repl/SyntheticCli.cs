using System.CommandLine;
using Spectre.Console;

namespace Odyssey.ConsoleUi.Tests.Repl;

/// <summary>
/// A small command tree for the REPL tests. Each call builds a new tree, so parallel tests never share
/// options.
/// </summary>
internal static class SyntheticCli
{
    /// <summary>
    /// <c>greet</c>; <c>echo</c> (alias <c>repeat</c>) with <c>--path</c>/<c>-p</c> and <c>--times</c>;
    /// <c>report show --format</c> and <c>report list</c>; <c>scan</c> (alias <c>check</c>); and a recursive
    /// <c>--verbose</c> that is no command's own flag.
    /// </summary>
    public static RootCommand BuildRoot()
    {
        var root = new RootCommand("Synthetic test CLI.");

        var verbose = new Option<bool>("--verbose") { Recursive = true };
        root.Options.Add(verbose);

        var greet = new Command("greet", "Print a greeting.");
        greet.SetAction(parseResult =>
        {
            parseResult.InvocationConfiguration.Output.WriteLine("hello");
            return 0;
        });
        root.Subcommands.Add(greet);

        var pathOption = new Option<string>("--path", "-p") { Description = "A directory." };
        var timesOption = new Option<int>("--times") { Description = "How many times." };
        var echo = new Command("echo", "Echo the resolved path.") { pathOption, timesOption };
        echo.Aliases.Add("repeat");
        echo.SetAction(parseResult =>
        {
            parseResult.InvocationConfiguration.Output.WriteLine($"path={parseResult.GetValue(pathOption)}");
            return 0;
        });
        root.Subcommands.Add(echo);

        var report = new Command("report", "Reporting commands.");
        var show = new Command("show", "Show a report.") { new Option<string>("--format") { Description = "Output format." } };
        show.SetAction(parseResult =>
        {
            parseResult.InvocationConfiguration.Output.WriteLine("report-show");
            return 0;
        });
        var list = new Command("list", "List reports.");
        list.SetAction(parseResult =>
        {
            parseResult.InvocationConfiguration.Output.WriteLine("report-list");
            return 0;
        });
        report.Subcommands.Add(show);
        report.Subcommands.Add(list);
        root.Subcommands.Add(report);

        var scan = new Command("scan", "Scan something.");
        scan.Aliases.Add("check");
        scan.SetAction(parseResult =>
        {
            parseResult.InvocationConfiguration.Output.WriteLine("scanned");
            return 0;
        });
        root.Subcommands.Add(scan);

        var boom = new Command("boom", "Throw on purpose.");
        boom.SetAction(new Func<ParseResult, int>(_ => throw new InvalidOperationException("kaboom")));
        root.Subcommands.Add(boom);

        var rootOption = new Option<string>("--root") { Description = "A directory." };
        var build = new Command("build", "Echo the resolved root.") { rootOption };
        build.SetAction(parseResult =>
        {
            parseResult.InvocationConfiguration.Output.WriteLine($"root={parseResult.GetValue(rootOption)}");
            return 0;
        });
        root.Subcommands.Add(build);

        return root;
    }

    /// <summary>
    /// A colourless ANSI console backed by a writer. With ANSI, <c>clear</c> writes an escape sequence
    /// instead of calling <see cref="Console.Clear"/>, which throws in a headless runner.
    /// </summary>
    public static (IAnsiConsole Console, StringWriter Writer) RecordingAnsi()
    {
        var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Yes,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
        });
        console.Profile.Width = 200;
        return (console, writer);
    }
}
