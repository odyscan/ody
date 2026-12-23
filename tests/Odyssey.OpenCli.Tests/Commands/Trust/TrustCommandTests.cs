using System.CommandLine;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;
using Odyssey.OpenCli.Commands;
using Odyssey.OpenCli.Commands.Trust;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Trust;

/// <summary>The command tree itself, against a temporary home directory.</summary>
public sealed class TrustCommandTests : IDisposable
{
    private readonly TempRepo _temp = new();

    private string _home => _temp.Root;

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// Not OdyCli.InvokeAsync: the real root builds trust against the user's home, with no seam to swap it.
    /// </summary>
    private (int Exit, string Stdout, string Stderr) Invoke(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var host = new CommandHost(TestLogFolder.Path, () => null);
        var root = new RootCommand("test");
        host.AddGlobalOptions(root);
        root.Subcommands.Add(TrustCommand.Create(host, _home));

        var exit = root.Parse(args)
            .Invoke(new InvocationConfiguration { Output = stdout, Error = stderr });
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private string[] FileEntries() => new TrustedHostsFile(NullLogger.Instance, _home).Entries.ToArray();

    [Test]
    public async Task Add_WritesTheHostToTheResolvedFile()
    {
        var (exit, _, _) = Invoke("trust", "add", "artifactory.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(FileEntries()).Contains("artifactory.corp");
    }

    [Test]
    public async Task Remove_IsWiredToRemoveRatherThanAdd()
    {
        Invoke("trust", "add", "artifactory.corp");

        var (exit, _, _) = Invoke("trust", "remove", "artifactory.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(FileEntries()).IsEmpty()
            .Because("both subcommands take one host and exit with success, so only the file tells them apart");
    }

    [Test]
    public async Task Remove_AHostThatWasNeverTrusted_ExitsNotFound()
    {
        var (exit, _, _) = Invoke("trust", "remove", "nexus.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);
    }

    [Test]
    public async Task List_ShowsWhatAddWrote()
    {
        Invoke("trust", "add", "artifactory.corp");

        var (exit, stdout, _) = Invoke("trust", "list");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("artifactory.corp");
    }

    [Test]
    public async Task Remove_Json_ReportsTheOutcomeForBothTheHitAndTheMiss()
    {
        Invoke("trust", "add", "artifactory.corp");

        var removed = Outcome(Invoke("trust", "remove", "artifactory.corp", "--json").Stdout);
        var missing = Outcome(Invoke("trust", "remove", "artifactory.corp", "--json").Stdout);

        await Assert.That(removed).IsEqualTo("removed");
        await Assert.That(missing).IsEqualTo("not-found");
    }

    [Test]
    public async Task Add_Json_ReportsAddedThenAlreadyPresent()
    {
        var first = Outcome(Invoke("trust", "add", "artifactory.corp", "--json").Stdout);
        var second = Outcome(Invoke("trust", "add", "artifactory.corp", "--json").Stdout);

        await Assert.That(first).IsEqualTo("added");
        await Assert.That(second).IsEqualTo("already-present");
    }

    [Test]
    public async Task Add_TheHttpForm_ReportsTheCleartextGrantItMade()
    {
        var (_, stdout, _) = Invoke("trust", "add", "http://nexus.corp", "--json");

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("permitsCleartext").GetBoolean()).IsTrue();
    }

    [Test]
    [Arguments("add")]
    [Arguments("remove")]
    public async Task BothVerbs_RefuseAnEntryTheGrammarRejects(string verb)
    {
        var (exit, _, stderr) = Invoke("trust", verb, "*.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("with no path, credentials or wildcards");
    }

    [Test]
    [Arguments("add")]
    [Arguments("remove")]
    public async Task BothVerbs_DocumentTheGrammarTheyEnforce(string verb)
    {
        var (_, stdout, _) = Invoke("trust", verb, "--help");

        await Assert.That(stdout).Contains("[http://]host[:port]");
    }

    private static string? Outcome(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("outcome").GetString();
    }
}
