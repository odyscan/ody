using System.CommandLine;
using Odyssey.ConsoleUi.Repl;

namespace Odyssey.OpenCli.E2E.Tests;

/// <summary>Runs the real <c>ody</c> command tree in-process: everything short of starting the binary.</summary>
// copy: no shared test library references Odyssey.OpenCli; the unit suite has the same one
internal static class OdyCli
{
    private static readonly string LogFolder = Path.Combine(Path.GetTempPath(), "ody-e2e-logs-" + Environment.ProcessId);

    public static async Task<(int ExitCode, string Stdout, string Stderr)> InvokeAsync(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = await CliBootstrapper.BuildRootCommand(LogFolder)
            .Parse(args, ReplParser.CreateConfiguration())
            .InvokeAsync(new InvocationConfiguration { Output = stdout, Error = stderr })
            .ConfigureAwait(false);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }
}
