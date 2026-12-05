using Spectre.Console;

namespace Odyssey.ConsoleUi.Repl;

/// <summary>What a <see cref="ReplSession"/> runs against: the console, standard error, settings and state.</summary>
internal sealed record ReplSessionContext(
    IAnsiConsole Console,
    TextWriter Error,
    ReplSessionConfig Config,
    ReplSessionState State);
