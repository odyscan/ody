using Spectre.Console;

namespace Odyssey.OpenCli.Output;

/// <summary>Whether ody's streams are terminals that take ANSI codes, and whether the user turned color off.</summary>
internal static class Terminal
{
    public static bool StdoutTakesAnsi => !Console.IsOutputRedirected && TakesAnsi(Console.Out);

    public static bool StderrTakesAnsi => !Console.IsErrorRedirected && TakesAnsi(Console.Error);

    /// <summary><c>NO_COLOR</c> set to anything turns color off (no-color.org).</summary>
    public static bool NoColorSet => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));

    private static bool TakesAnsi(TextWriter writer) =>
        AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) }).Profile.Capabilities.Ansi;
}
