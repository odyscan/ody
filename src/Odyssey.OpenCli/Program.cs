using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Telemetry;
using Odyssey.OpenCli;
using Odyssey.OpenCli.Logging;
using Odyssey.OpenCli.Repl;

try
{
    IReplLauncher? launcher = ReplActivation.ShouldOfferRepl(Console.IsInputRedirected, Console.IsOutputRedirected)
        ? new PrettyPromptReplLauncher()
        : null;
    using var traceExport = CliTraceExport.Start(OpenCliTelemetry.ServiceName);
    return await CliBootstrapper.InvokeAsync(CliBootstrapper.BuildRootCommand(launcher, RunLogFolder.UserDirectory), args, Console.Out, Console.Error);
}
catch (Exception ex)
{
    return CliBootstrapper.FailUnexpected(null, ex, Console.Out, Console.Error);
}
