using System.CommandLine;
using Odyssey.ConsoleUi.Repl;

namespace Odyssey.OpenCli.Tests;

/// <summary>Runs <c>ody</c> in-process on the real command tree, parsing arguments the way the binary does.</summary>
internal static class OdyCli
{
    public static async Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = await CliBootstrapper.BuildRootCommand(TestLogFolder.Path)
            .Parse(args, ReplParser.CreateConfiguration())
            .InvokeAsync(new InvocationConfiguration { Output = stdout, Error = stderr });
        return (exit, stdout.ToString(), stderr.ToString());
    }
}
