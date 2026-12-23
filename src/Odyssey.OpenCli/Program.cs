using Odyssey.ConsoleUi.Output;
using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Telemetry;
using Odyssey.OpenCli;
using Odyssey.OpenCli.Logging;
using Odyssey.OpenCli.Repl;

var startedWith = Console.OutputEncoding;
var replacedEncoding = Terminal.TryUseUtf8();
var error = StatusLineWriter.ForConsole(
    Terminal.ShowsUnicode(startedWith, replacedEncoding is not null, OperatingSystem.IsWindows()));
try
{
    IReplLauncher? launcher = ReplActivation.ShouldOfferRepl(Console.IsInputRedirected, Console.IsOutputRedirected)
        ? new PrettyPromptReplLauncher(error)
        : null;
    using var traceExport = CliTraceExport.Start(OpenCliTelemetry.ServiceName);
    var root = CliBootstrapper.BuildRootCommand(
        launcher, RunLogFolder.UserDirectory, stdoutIsTerminal: Terminal.StdoutTakesAnsi, noColor: Terminal.NoColorSet);
    return await CliBootstrapper.InvokeAsync(root, args, Console.Out, error);
}
catch (Exception ex)
{
    return CliBootstrapper.FailUnexpected(null, ex, Console.Out, error);
}
finally
{
    (error as StatusLineWriter)?.Dispose();
    _ = Terminal.TryRestoreEncoding(replacedEncoding);
}
