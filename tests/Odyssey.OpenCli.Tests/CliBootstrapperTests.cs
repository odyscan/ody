using System.CommandLine;
using System.Reflection;
using System.Text.Json;
using Odyssey.ConsoleUi.Repl;

namespace Odyssey.OpenCli.Tests;

public sealed class CliBootstrapperTests
{
    private static (int ExitCode, string Stdout, string Stderr) Invoke(params string[] args) =>
        Invoke(CliBootstrapper.BuildRootCommand(TestLogFolder.Path), args);

    private static (int ExitCode, string Stdout, string Stderr) InvokeInShell(params string[] args) =>
        Invoke(CliBootstrapper.BuildRootCommand(replLauncher: null, TestLogFolder.Path, interactive: true), args);

    private static (int ExitCode, string Stdout, string Stderr) Invoke(RootCommand root, string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = root
            .Parse(args)
            .Invoke(new InvocationConfiguration { Output = stdout, Error = stderr });
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    private static string ExpectedAssemblyVersion()
    {
        var assembly = typeof(CliBootstrapper).Assembly;
        return assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";
    }

    [Test]
    public async Task BuildRootCommand_Help_ExitsZeroWithDescription()
    {
        var (exitCode, stdout, _) = Invoke("--help");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("ody - finds changes in your NuGet and npm dependencies");
    }

    [Test]
    public async Task BuildRootCommand_Version_ExitsZeroWithExpectedVersion()
    {
        var (exitCode, stdout, _) = Invoke("--version");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout.Trim()).IsEqualTo(ExpectedAssemblyVersion())
            .Because("--version prints the full informational version, with a Release build's \"+<sha>\", as System.CommandLine's own does");
    }

    /// <summary>
    /// Help only: running the action would touch the real ~/.ody/trusted-hosts. The REPL's completions read this
    /// tree too.
    /// </summary>
    [Test]
    public async Task BuildRootCommand_TrustHelp_ListsTheThreeSubcommands()
    {
        var (exitCode, stdout, _) = Invoke("trust", "--help");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("add");
        await Assert.That(stdout).Contains("list");
        await Assert.That(stdout).Contains("remove");
    }

    [Test]
    public async Task BuildRootCommand_JsonFlag_WritesValidCompactJson()
    {
        var (exitCode, stdout, _) = Invoke("--json");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("tool").GetString()).IsEqualTo("ody");
        await Assert.That(document.RootElement.GetProperty("status").GetString()).IsEqualTo("ready");

        await Assert.That(stdout.TrimEnd('\r', '\n').Contains('\n')).IsFalse();
    }

    [Test]
    public async Task BuildRootCommand_VerboseFlag_IsRecognisedOnRootAndSubcommand()
    {
        var root = CliBootstrapper.BuildRootCommand(TestLogFolder.Path);
        var config = ReplParser.CreateConfiguration();

        var bare = root.Parse(["--verbose"], config);
        var nested = root.Parse(["scan", "--verbose"], config);
        var shortForm = root.Parse(["scan", "-v"], config);
        var absent = root.Parse(["scan"], config);

        await Assert.That(bare.Errors).IsEmpty();
        await Assert.That(nested.Errors).IsEmpty();
        await Assert.That(shortForm.Errors).IsEmpty();
        await Assert.That(bare.GetValue<bool>("--verbose")).IsTrue();
        await Assert.That(nested.GetValue<bool>("--verbose")).IsTrue();
        await Assert.That(shortForm.GetValue<bool>("--verbose")).IsTrue();
        await Assert.That(absent.GetValue<bool>("--verbose")).IsFalse();
    }

    [Test]
    public async Task BuildRootCommand_VerboseSession_DefaultsVerboseOnEveryCommand()
    {
        var root = CliBootstrapper.BuildRootCommand(replLauncher: null, TestLogFolder.Path, verbose: true);
        var config = ReplParser.CreateConfiguration();

        var nested = root.Parse(["scan"], config);

        await Assert.That(nested.Errors).IsEmpty();
        await Assert.That(nested.GetValue<bool>("--verbose")).IsTrue()
            .Because("the REPL builds its tree once per session, so a bare 'ody --verbose' must reach every line typed in it");
    }

    [Test]
    public async Task BuildRootCommand_JsonPrettyFlag_WritesIndentedJson()
    {
        var (exitCode, stdout, _) = Invoke("--json-pretty");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("tool").GetString()).IsEqualTo("ody");

        await Assert.That(stdout.TrimEnd('\r', '\n').Contains('\n')).IsTrue();
    }

    [Test]
    public async Task BuildRootCommand_HelpWithJson_EmitsJsonHelpDocument()
    {
        var (exitCode, stdout, _) = Invoke("--help", "--json");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("description").GetString())
            .IsEqualTo(CliBootstrapper.Description);
        await Assert.That(document.RootElement.GetProperty("options").GetArrayLength())
            .IsGreaterThan(0);
        await Assert.That(document.RootElement.GetProperty("commands").GetArrayLength())
            .IsGreaterThan(0);
    }

    [Test]
    public async Task BuildRootCommand_VersionWithJson_EmitsJsonVersionDocument()
    {
        var (exitCode, stdout, _) = Invoke("--version", "--json");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("version").GetString())
            .IsEqualTo(ExpectedAssemblyVersion());
    }

    [Test]
    public async Task BuildRootCommand_NoArguments_WritesHumanReadableText()
    {
        var (exitCode, stdout, _) = Invoke();

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("ody - finds changes");
    }

    [Test]
    public async Task BuildRootCommand_UnknownOption_ExitsNonZero()
    {
        var (exitCode, _, _) = Invoke("--definitely-not-an-option");

        await Assert.That(exitCode).IsNotEqualTo(ExitCodes.Success);
    }

    [Test]
    [Arguments("--help", "[command] [options]")]
    [Arguments("scan --help", "scan [options]")]
    [Arguments("report", "report [command] [options]")]
    [Arguments("scan --bogus", "scan [options]")]
    public async Task BuildRootCommand_HelpText_NamesTheToolOnlyOutsideTheShell(string line, string usage)
    {
        var args = line.Split(' ');

        var shell = InvokeInShell(args).Stdout;
        var terminal = Invoke(args).Stdout;

        await Assert.That(shell.Split(Environment.NewLine)).Contains($"  {usage}");
        await Assert.That(terminal.Split(Environment.NewLine)).Contains($"  {RootCommand.ExecutableName} {usage}");
    }

    [Test]
    public async Task BuildRootCommand_RootHelpInShell_KeepsTheProductNameInTheDescription()
    {
        var (_, stdout, _) = InvokeInShell("--help");

        await Assert.That(stdout).Contains($"  {CliBootstrapper.Description}");
    }

    [Test]
    public async Task BuildRootCommand_StatusText_NamesTheToolOnlyOutsideTheShell()
    {
        await Assert.That(InvokeInShell().Stdout).Contains("Run '--help' for usage.");
        await Assert.That(Invoke().Stdout).Contains("Run 'ody --help' for usage.");
    }

    [Test]
    [Arguments("--json")]
    [Arguments("--help --json")]
    [Arguments("scan --help --json")]
    public async Task BuildRootCommand_JsonInShell_IsTheSameAsOutside(string line)
    {
        var args = line.Split(' ');

        await Assert.That(InvokeInShell(args).Stdout).IsEqualTo(Invoke(args).Stdout);
    }
}
