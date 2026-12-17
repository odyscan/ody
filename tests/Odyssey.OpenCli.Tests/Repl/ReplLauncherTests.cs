using System.CommandLine;
using Odyssey.OpenCli.Repl;

namespace Odyssey.OpenCli.Tests.Repl;

public sealed class ReplLauncherTests
{
    [Test]
    public async Task BareInvocation_WithoutLauncher_WritesStatusAndNoBanner()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var exitCode = await CliBootstrapper.BuildRootCommand(TestLogFolder.Path)
            .Parse([])
            .InvokeAsync(new InvocationConfiguration { Output = stdout, Error = stderr });

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var output = stdout.ToString();
        await Assert.That(output).Contains(CliBootstrapper.Description);
        await Assert.That(output).DoesNotContain("▐");
    }

    [Test]
    public async Task BareInvocation_WithLauncherInTextMode_LaunchesRepl()
    {
        var launcher = new FakeReplLauncher();
        var stdout = new StringWriter();

        var exitCode = await CliBootstrapper.BuildRootCommand(launcher, TestLogFolder.Path)
            .Parse([])
            .InvokeAsync(new InvocationConfiguration { Output = stdout, Error = new StringWriter() });

        await Assert.That(launcher.Launched).IsTrue();
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
    }

    [Test]
    public async Task BareInvocation_WithLauncherButJsonRequested_WritesStatusInsteadOfRepl()
    {
        var launcher = new FakeReplLauncher();
        var stdout = new StringWriter();

        var exitCode = await CliBootstrapper.BuildRootCommand(launcher, TestLogFolder.Path)
            .Parse(["--json"])
            .InvokeAsync(new InvocationConfiguration { Output = stdout, Error = new StringWriter() });

        await Assert.That(launcher.Launched).IsFalse();
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout.ToString()).Contains("\"tool\"");
    }

    [Test]
    public async Task BareInvocation_WithVerbose_ForwardsVerboseToRepl()
    {
        var launcher = new FakeReplLauncher();

        await CliBootstrapper.BuildRootCommand(launcher, TestLogFolder.Path)
            .Parse(["--verbose"])
            .InvokeAsync(new InvocationConfiguration { Output = new StringWriter(), Error = new StringWriter() });

        await Assert.That(launcher.Launched).IsTrue();
        await Assert.That(launcher.Verbose).IsTrue();
    }

    [Test]
    [Arguments(new[] { "--no-color" }, false, true)]
    [Arguments(new string[0], true, true)]
    [Arguments(new string[0], false, false)]
    public async Task BareInvocation_WithNoColorFlagOrVariable_ForwardsNoColorToRepl(
        string[] args, bool noColorVariable, bool expected)
    {
        var launcher = new FakeReplLauncher();

        await CliBootstrapper.BuildRootCommand(launcher, TestLogFolder.Path, noColor: noColorVariable)
            .Parse(args)
            .InvokeAsync(new InvocationConfiguration { Output = new StringWriter(), Error = new StringWriter() });

        await Assert.That(launcher.NoColor).IsEqualTo(expected);
    }

    private sealed class FakeReplLauncher : IReplLauncher
    {
        public bool Launched { get; private set; }

        public bool Verbose { get; private set; }

        public bool NoColor { get; private set; }

        public Task<int> LaunchAsync(bool verbose, bool noColor, CancellationToken cancellationToken)
        {
            Launched = true;
            Verbose = verbose;
            NoColor = noColor;
            return Task.FromResult(ExitCodes.Success);
        }
    }
}
