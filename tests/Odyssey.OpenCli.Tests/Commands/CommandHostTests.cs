using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.ConsoleUi.Discovery;
using Odyssey.ConsoleUi.Output;
using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using TUnit.Assertions.Enums;

namespace Odyssey.OpenCli.Tests.Commands;

public sealed class CommandHostTests : IDisposable
{
    /// <summary>
    /// Differs from the tree's "group run", so a test can tell the label apart from the command's path.
    /// </summary>
    private const string Label = "the label";

    private readonly TempWorkspace _repo = TempWorkspace.Create("odyssey-host");

    public void Dispose()
    {
        OpenCliHostFactory.HostConfigurationHook = null;
        _repo.Dispose();
    }

    [Test]
    public async Task WorkspaceOptionFor_EveryCommandWithAPathOption_FindsIt()
    {
        var withPath = AllCommands(CliBootstrapper.BuildRootCommand(TestLogFolder.Path))
            .Where(command => command.Options.Any(option => option.Name == "--path"))
            .ToList();

        await Assert.That(withPath).IsNotEmpty();
        foreach (var command in withPath)
        {
            await Assert.That(CommandHost.WorkspaceOptionFor(command)?.Name).IsEqualTo("--path")
                .Because($"'{command.Name}' must get --path from SetInvocation(workspace: true); "
                    + "a --path it declares itself never receives the REPL's cd workspace");
        }
    }

    [Test]
    [Arguments("search npm lodash")]
    [Arguments("search nuget Serilog")]
    [Arguments("details npm lodash")]
    [Arguments("details nuget Serilog")]
    [Arguments("trust add corp.example")]
    [Arguments("trust list")]
    [Arguments("trust remove corp.example")]
    public async Task WorkspaceOptionFor_CommandWithoutWorkspace_ReturnsNull(string line)
    {
        var command = CliBootstrapper.BuildRootCommand(TestLogFolder.Path).Parse(line).CommandResult.Command;

        await Assert.That(CommandHost.WorkspaceOptionFor(command)).IsNull();
    }

    [Test]
    public async Task SetInvocation_GlobalFlags_ReachTheInvocation()
    {
        CommandInvocation? seen = null;

        await InvokeAsync(workspace: false, invocation => seen = invocation, "group", "run", "--json-pretty");

        await Assert.That(seen!.Context.Format).IsEqualTo(OutputFormat.Json);
        await Assert.That(seen.Context.Pretty).IsTrue();
    }

    [Test]
    public async Task SetInvocation_OneShotHost_WritesPlainAndNeverPrompts()
    {
        CommandInvocation? seen = null;

        await InvokeAsync(workspace: false, invocation => seen = invocation, "group", "run");

        await Assert.That(seen!.Context.Color).IsFalse();
        await Assert.That(seen.Context.Interactive).IsFalse();
    }

    [Test]
    public async Task SetInvocation_InteractiveHost_WritesColourAndMayPrompt()
    {
        CommandInvocation? seen = null;

        await InvokeAsync(new CommandHost(TestLogFolder.Path, () => null, interactive: true), workspace: false, invocation => seen = invocation, "group", "run");

        await Assert.That(seen!.Context.Color).IsTrue();
        await Assert.That(seen.Context.Interactive).IsTrue();
    }

    [Test]
    public async Task SetInvocation_StdoutIsATerminal_WritesColourButMayNotPrompt()
    {
        CommandInvocation? seen = null;

        await InvokeAsync(new CommandHost(TestLogFolder.Path, () => null, stdoutIsTerminal: true), workspace: false, invocation => seen = invocation, "group", "run");

        await Assert.That(seen!.Context.Color).IsTrue();
        await Assert.That(seen.Context.Interactive).IsFalse();
    }

    [Test]
    [Arguments("--no-color")]
    [Arguments("--json")]
    public async Task SetInvocation_NoColorOrJson_WritesNoColourEvenInTheRepl(string flag)
    {
        CommandInvocation? seen = null;

        await InvokeAsync(new CommandHost(TestLogFolder.Path, () => null, interactive: true), workspace: false, invocation => seen = invocation, "group", "run", flag);

        await Assert.That(seen!.Context.Color).IsFalse();
    }

    [Test]
    public async Task SetInvocation_HostWithNoColor_WritesNoColourOnATerminal()
    {
        CommandInvocation? seen = null;
        var host = new CommandHost(TestLogFolder.Path, () => null, interactive: true, stdoutIsTerminal: true, noColor: true);

        await InvokeAsync(host, workspace: false, invocation => seen = invocation, "group", "run");

        await Assert.That(seen!.Context.Color).IsFalse()
            .Because("NO_COLOR and a bare ody --no-color reach every command this way");
    }

    [Test]
    [Arguments(new string[0], true)]
    [Arguments(new[] { "--no-color" }, false)]
    public async Task SetInvocation_StatusLineStderr_IsColoredUnlessTurnedOff(string[] flags, bool expected)
    {
        var host = new CommandHost(TestLogFolder.Path, () => null);
        var command = new Command("run");
        host.SetInvocation(command, Label, workspace: false, (_, _, _) => Task.FromResult(ExitCodes.Success));
        var root = new RootCommand { command };
        host.AddGlobalOptions(root);
        using var stderr = new StatusLineWriter(TextWriter.Null, () => 80, Timeout.InfiniteTimeSpan);

        await root.Parse(["run", .. flags], ReplParser.CreateConfiguration())
            .InvokeAsync(new InvocationConfiguration { Output = TextWriter.Null, Error = stderr });

        await Assert.That(stderr.Colored).IsEqualTo(expected);
    }

    [Test]
    public async Task SetInvocation_WorkspaceCommand_ResolvesThePathToAnAbsoluteRoot()
    {
        CommandInvocation? seen = null;

        await InvokeAsync(workspace: true, invocation => seen = invocation, "group", "run", "--path", _repo.Root);

        await Assert.That(seen!.RepositoryRoot).IsEqualTo(Path.GetFullPath(_repo.Root));
    }

    [Test]
    public async Task SetInvocation_PathDoesNotExist_RefusesWithTheCommandLabel()
    {
        var missing = Path.Combine(_repo.Root, "missing");
        var ran = false;

        var (exit, stderr) = await InvokeAsync(workspace: true, _ => ran = true, "group", "run", "--path", missing);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(ran).IsFalse();
        await Assert.That(stderr.TrimEnd())
            .IsEqualTo($"ody {Label}: path '{missing}' does not exist or is not a directory.");
    }

    [Test]
    public async Task SetInvocation_BlankIdentifier_RefusesWithTheCommandLabel()
    {
        var ran = false;

        var (exit, stderr) = await InvokeAsync(workspace: false, _ => ran = true, "group", "run", "--identifier", " ");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(ran).IsFalse();
        await Assert.That(stderr).StartsWith($"ody {Label}: --identifier cannot be blank");
    }

    [Test]
    public async Task SetInvocation_IdentifierWithoutAValueBeforeJson_RefusesWithTheCommandLabel()
    {
        var ran = false;

        var (exit, stderr) = await InvokeAsync(
            workspace: false, _ => ran = true, "group", "run", "-i", "polly", "-i", "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(ran).IsFalse();
        await Assert.That(stderr).StartsWith($"ody {Label}: --identifier needs a value each time it is given");
    }

    [Test]
    public async Task SetInvocation_Scope_ReachesTheInvocation()
    {
        CommandInvocation? seen = null;

        await InvokeAsync(workspace: false, invocation => seen = invocation, "group", "run", "-e", "npm", "-i", "lodash*", "-i", "chalk");

        await Assert.That(seen!.Filter.Ecosystems).IsEquivalentTo(["npm"]);
        await Assert.That(seen.Filter.IdentifierPatterns).IsEquivalentTo(["lodash*", "chalk"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task SetInvocation_ServicesNeverUsed_BuildsNoProvider()
    {
        var builds = 0;
        OpenCliHostFactory.HostConfigurationHook = _ => builds++;

        await InvokeAsync(workspace: true, _ => { }, "group", "run", "--path", _repo.Root);

        await Assert.That(builds).IsEqualTo(0);
    }

    [Test]
    public async Task SetInvocation_ServicesUsedTwice_BuildsOneProvider()
    {
        var builds = 0;
        OpenCliHostFactory.HostConfigurationHook = _ => builds++;

        await InvokeAsync(workspace: true, invocation =>
        {
            _ = invocation.Services;
            _ = invocation.Services;
        }, "group", "run", "--path", _repo.Root);

        await Assert.That(builds).IsEqualTo(1);
    }

    [Test]
    public async Task SetInvocation_CommandWithoutWorkspace_GetsTheEnginesProvider()
    {
        object? handler = new();

        await InvokeAsync(workspace: false, invocation =>
            handler = invocation.Services.GetService<ScanCommandHandler>(), "group", "run");

        await Assert.That(handler).IsNull();
    }

    [Test]
    public async Task SetInvocation_CredentialHosts_ReachTheAllowlist()
    {
        var allowed = false;
        var host = new CommandHost(TestLogFolder.Path, () => null);
        var command = new Command("run");
        host.SetInvocation(
            command,
            Label,
            workspace: true,
            (invocation, _, _) =>
            {
                allowed = invocation.Services.GetRequiredService<CredentialHostAllowlist>().Allows("nexus.corp", 443);
                return Task.FromResult(ExitCodes.Success);
            },
            credentialHosts: _ => ["nexus.corp"]);

        await InvokeAsync(host, command, "run", "--path", _repo.Root);

        await Assert.That(allowed).IsTrue();
    }

    [Test]
    public async Task SetInvocation_CommandWarnsThenThrows_StillEndsWithTheClosingLine()
    {
        var host = new CommandHost(TestLogFolder.Path, () => null);
        var command = new Command("run");
        host.SetInvocation(command, Label, workspace: false, (invocation, _, _) =>
        {
            using var loggerFactory = invocation.CreateLoggerFactory();
            loggerFactory.CreateLogger("Odyssey.Probe").LogWarning("source down");
            throw new InvalidOperationException("boom");
        });

        var root = new RootCommand { command };
        host.AddGlobalOptions(root);
        var stderr = new StringWriter();

        var configuration = new InvocationConfiguration
        {
            Output = TextWriter.Null,
            Error = stderr,
            EnableDefaultExceptionHandler = false,
        };

        await Assert.That(async () => await root.Parse(["run"], ReplParser.CreateConfiguration()).InvokeAsync(configuration))
            .Throws<InvalidOperationException>();
        await Assert.That(stderr.ToString()).Contains("1 warning →")
            .Because("a run that fails is the one whose log the user most needs");
    }

    private static IEnumerable<Command> AllCommands(Command command) =>
        command.Subcommands.SelectMany(AllCommands).Prepend(command);

    private static Task<(int Exit, string Stderr)> InvokeAsync(
        bool workspace, Action<CommandInvocation> run, params string[] args) =>
        InvokeAsync(new CommandHost(TestLogFolder.Path, () => null), workspace, run, args);

    private static Task<(int Exit, string Stderr)> InvokeAsync(
        CommandHost host, bool workspace, Action<CommandInvocation> run, params string[] args)
    {
        var filterOptions = DiscoveryFilterOptions.Create("Ecosystems.", "Identifier glob.");
        var command = new Command("run");
        filterOptions.AddTo(command);
        host.SetInvocation(command, Label, workspace, (invocation, _, _) =>
        {
            run(invocation);
            return Task.FromResult(ExitCodes.Success);
        }, filterOptions);

        return InvokeAsync(host, new Command("group") { command }, args);
    }

    private static async Task<(int Exit, string Stderr)> InvokeAsync(CommandHost host, Command command, params string[] args)
    {
        var root = new RootCommand();
        host.AddGlobalOptions(root);
        root.Subcommands.Add(command);

        var stderr = new StringWriter();
        var exit = await root.Parse(args, ReplParser.CreateConfiguration())
            .InvokeAsync(new InvocationConfiguration { Output = TextWriter.Null, Error = stderr });
        return (exit, stderr.ToString());
    }
}
