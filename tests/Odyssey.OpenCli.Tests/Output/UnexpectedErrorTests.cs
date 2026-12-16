using System.CommandLine;
using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Tests.Repl;

namespace Odyssey.OpenCli.Tests.Output;

public sealed class UnexpectedErrorTests
{
    private const string Failure = "boom at /home/someone/secret";
    private const string ErrorObject =
        "{\"command\":\"ody\",\"error\":{\"code\":\"general-error\",\"message\":\"unexpected error: InvalidOperationException\"}}\n";

    [Test]
    [Arguments(new[] { "boom", "--json" }, ErrorObject)]
    [Arguments(new[] { "boom", "--json=true" }, ErrorObject)]
    [Arguments(new[] { "boom" }, "")]
    [Arguments(new[] { "boom", "--json=false" }, "")]
    [Arguments(new[] { "boom", "--", "--json" }, "")]
    public async Task InvokeAsync_CommandThrows_ReportsItWithoutAStackTrace(string[] args, string expectedStdout)
    {
        var (exit, stdout, stderr) = await InvokeAsync(writeFirst: false, args);

        await Assert.That(exit).IsEqualTo(ExitCodes.GeneralError);
        await Assert.That(stdout).IsEqualTo(expectedStdout)
            .Because("the object names the exception type only; its message stays on stderr");
        await Assert.That(stderr).IsEqualTo($"ody: unexpected error: InvalidOperationException: {Failure}\n");
    }

    [Test]
    public async Task InvokeAsync_CommandThrowsAfterWriting_PrintsNoSecondDocument()
    {
        var (exit, stdout, stderr) = await InvokeAsync(writeFirst: true, "boom", "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.GeneralError);
        await Assert.That(stdout).IsEqualTo("{\"partial\":true}\n");
        await Assert.That(stderr).Contains("ody: unexpected error: InvalidOperationException");
    }

    [Test]
    [Arguments("boom --json", true)]
    [Arguments("boom", false)]
    public async Task Repl_CommandThrows_AddsTheObjectOnlyUnderJson(string line, bool expectObject)
    {
        var (console, writer) = ReplTestHarness.CreateConsole();
        var error = new StringWriter();
        var config = ReplTestHarness.Config(ThrowingRoot(writeFirst: false), reportException: CliBootstrapper.ReportReplException);

        await ReplSession.RunAsync(
            new FakeReplInputSource(line, "exit"),
            new ReplSessionContext(console, error, config, new ReplSessionState(Environment.CurrentDirectory)),
            CancellationToken.None);

        await Assert.That(error.ToString()).Contains($"Error: {Failure}");
        await Assert.That(writer.ToString().Contains(ErrorObject.TrimEnd(), StringComparison.Ordinal)).IsEqualTo(expectObject);
    }

    private static async Task<(int Exit, string Stdout, string Stderr)> InvokeAsync(bool writeFirst, params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = await CliBootstrapper.InvokeAsync(ThrowingRoot(writeFirst), args, stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private static RootCommand ThrowingRoot(bool writeFirst)
    {
        var root = CliBootstrapper.BuildRootCommand(TestLogFolder.Path);
        var boom = new Command("boom") { new Argument<string[]>("rest") { Arity = ArgumentArity.ZeroOrMore } };
        boom.SetAction(int (parseResult) =>
        {
            if (writeFirst)
            {
                parseResult.InvocationConfiguration.Output.WriteLine("{\"partial\":true}");
            }

            throw new InvalidOperationException(Failure);
        });
        root.Subcommands.Add(boom);
        return root;
    }
}
