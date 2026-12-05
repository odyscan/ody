using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;
using Odyssey.OpenCli.Commands.Trust;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Trust;

public sealed class TrustCommandHandlerTests : IDisposable
{
    private readonly TempRepo _temp = new();
    private string? _environmentValue;

    private string _home => _temp.Root;

    public void Dispose() => _temp.Dispose();

    private TrustCommandHandler CreateHandler() => new(new TrustedHostsFile(NullLogger.Instance, _home), EnvironmentLookup);

    private string? EnvironmentLookup(string name) =>
        name == CredentialHostAllowlistSource.EnvironmentVariableName ? _environmentValue : null;

    private (int Exit, string Stdout, string Stderr) Add(string entry, OutputFormat format = OutputFormat.Text)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = CreateHandler().Add(entry, OutputContext.Text(stdout, stderr) with { Format = format });
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private (int Exit, string Stdout, string Stderr) Remove(string entry, OutputFormat format = OutputFormat.Text)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = CreateHandler().Remove(entry, OutputContext.Text(stdout, stderr) with { Format = format });
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private (int Exit, string Stdout) List(OutputFormat format = OutputFormat.Text)
    {
        var stdout = new StringWriter();
        var exit = CreateHandler().List(OutputContext.Text(stdout) with { Format = format });
        return (exit, stdout.ToString());
    }

    [Test]
    public async Task Add_ANewHost_TrustsItAndNamesTheFile()
    {
        var (exit, stdout, _) = Add("artifactory.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("artifactory.corp");
        await Assert.That(stdout).Contains(CredentialHostAllowlistSource.TrustedHostsFileName);
        await Assert.That(new TrustedHostsFile(NullLogger.Instance, _home).Entries).Contains("artifactory.corp");
    }

    [Test]
    public async Task Add_AnEntryAlreadyTrusted_SucceedsAndSaysSo()
    {
        Add("artifactory.corp");

        var (exit, stdout, _) = Add("artifactory.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("already trusted");
    }

    [Test]
    [Arguments("https://user:dummy-s3cret@feeds.corp")]
    [Arguments("user:dummy-s3cret@feeds.corp")]
    public async Task Add_AnEntryWithCredentials_KeepsThePasswordOutOfBothStreams(string entry)
    {
        var (exit, stdout, stderr) = Add(entry, OutputFormat.Json);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stdout).Contains("invalid-usage");
        await Assert.That(stdout).DoesNotContain("dummy-s3cret");
        await Assert.That(stderr).DoesNotContain("dummy-s3cret");
    }

    [Test]
    [Arguments("*.corp")]
    [Arguments("https://feeds.corp/api/npm")]
    public async Task Add_AnEntryTheGrammarRefuses_FailsWithInvalidUsageAndShowsTheGrammar(string entry)
    {
        var (exit, _, stderr) = Add(entry);

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage)
            .Because("accepting it would write a line that later parses to nothing, "
                + "while the user believes the host is trusted");
        await Assert.That(stderr).Contains("[http://]host[:port]");
    }

    [Test]
    public async Task Add_ACleartextEntry_SaysTheCredentialTravelsUnencrypted()
    {
        var (exit, stdout, _) = Add("http://nexus.corp:8081");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("unencrypted")
            .Because("the scheme is what grants cleartext, so the grant is said back");
    }

    [Test]
    public async Task Add_AnHttpsEntry_SaysNothingAboutCleartext()
    {
        var (_, stdout, _) = Add("artifactory.corp");

        await Assert.That(stdout).DoesNotContain("unencrypted");
    }

    [Test]
    public async Task Add_Json_ReportsTheOutcomeAndTheCleartextGrant()
    {
        var (_, stdout, _) = Add("http://nexus.corp", OutputFormat.Json);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo(TrustCommand.AddLabel);
        await Assert.That(root.GetProperty("outcome").GetString()).IsEqualTo("added");
        await Assert.That(root.GetProperty("permitsCleartext").GetBoolean()).IsTrue();
    }

    [Test]
    public async Task Remove_AnExistingEntry_DropsIt()
    {
        Add("artifactory.corp");

        var (exit, stdout, _) = Remove("artifactory.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("Removed artifactory.corp");
        await Assert.That(new TrustedHostsFile(NullLogger.Instance, _home).Entries).IsEmpty();
    }

    [Test]
    public async Task Remove_AnEntryThatWasNeverTrusted_ReportsNotFound()
    {
        var (exit, stdout, _) = Remove("artifactory.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);
        await Assert.That(stdout).Contains("nothing to remove");
    }

    [Test]
    public async Task Remove_AnEntryTheGrammarRefuses_FailsWithInvalidUsage()
    {
        var (exit, _, stderr) = Remove("*.corp");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).IsNotEmpty();
    }

    [Test]
    [Arguments("*.corp")]
    [Arguments("feeds.corp/path")]
    public async Task AddAndRemove_DescribeTheSameRefusalTheSameWay(string entry)
    {
        var (addExit, _, addError) = Add(entry);
        var (removeExit, _, removeError) = Remove(entry);

        await Assert.That(addExit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(removeExit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(addError).Contains("with no path, credentials or wildcards");
        await Assert.That(removeError).Contains("with no path, credentials or wildcards");
    }

    [Test]
    public async Task List_WhenNothingIsTrusted_SaysSoAndNamesTheFile()
    {
        var (exit, stdout) = List();

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("No hosts are trusted");
        await Assert.That(stdout).Contains(CredentialHostAllowlistSource.TrustedHostsFileName);
    }

    [Test]
    public async Task List_ShowsFileAndEnvironmentEntriesWithTheirSource()
    {
        Add("artifactory.corp");
        _environmentValue = "nexus.corp, mirror.corp";

        var (_, stdout) = List();

        await Assert.That(stdout).Contains("artifactory.corp");
        await Assert.That(stdout).Contains("nexus.corp");
        await Assert.That(stdout).Contains("mirror.corp");
        await Assert.That(stdout).Contains(CredentialHostAllowlistSource.EnvironmentVariableName)
            .Because("the answer to \"why isn't my host trusted?\" is often which source an entry is in");
    }

    [Test]
    public async Task List_Json_CarriesEachEntryWithItsSource()
    {
        Add("artifactory.corp");
        _environmentValue = "nexus.corp";

        var (_, stdout) = List(OutputFormat.Json);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo(TrustCommand.ListLabel);

        var entries = root.GetProperty("entries");
        await Assert.That(entries.GetArrayLength()).IsEqualTo(2);
        await Assert.That(entries[0].GetProperty("entry").GetString()).IsEqualTo("artifactory.corp");
        await Assert.That(entries[0].GetProperty("source").GetString())
            .IsEqualTo(CredentialHostAllowlistSource.FileSource);
        await Assert.That(entries[1].GetProperty("source").GetString())
            .IsEqualTo(CredentialHostAllowlistSource.EnvironmentSource);
        await Assert.That(entries[0].GetProperty("honoured").GetBoolean()).IsTrue();
    }

    [Test]
    public async Task List_AnEntryTheParserWillDiscard_IsShownAsIgnoredRatherThanAsTrust()
    {
        _environmentValue = "*.corp, not a host, feeds.corp/path";

        var (_, stdout) = List();

        var rows = stdout.Split('\n').Where(line => line.Contains('│')).ToList();
        await Assert.That(rows.Count(line => line.Contains("ignored", StringComparison.Ordinal))).IsEqualTo(3);
        await Assert.That(rows.Any(line => line.Contains("trusted", StringComparison.Ordinal))).IsFalse();
        await Assert.That(stdout).Contains("ignored entries are not");
    }

    [Test]
    public async Task List_Json_MarksTheEntriesAScanWillDiscard()
    {
        _environmentValue = "nexus.corp, *.corp";

        var (_, stdout) = List(OutputFormat.Json);

        using var document = JsonDocument.Parse(stdout);
        var entries = document.RootElement.GetProperty("entries");
        await Assert.That(entries[0].GetProperty("honoured").GetBoolean()).IsTrue();
        await Assert.That(entries[1].GetProperty("honoured").GetBoolean()).IsFalse();
    }

    [Test]
    public async Task List_MergesTheSourcesTheSameWayAScanDoes()
    {
        Add("artifactory.corp");
        _environmentValue = " nexus.corp , , mirror.corp ";

        var listed = List(OutputFormat.Json).Stdout;
        var allowlist = CredentialHostAllowlistSource.Compose(
            homeDirectory: _home, environmentLookup: EnvironmentLookup);

        using var document = JsonDocument.Parse(listed);
        var entries = document.RootElement.GetProperty("entries");
        await Assert.That(entries.GetArrayLength()).IsEqualTo(3);
        foreach (var entry in entries.EnumerateArray())
        {
            var host = entry.GetProperty("entry").GetString()!;
            await Assert.That(allowlist.Allows(host, 443)).IsTrue();
        }
    }

    [Test]
    public async Task Add_ThenList_ShowsWhatTheNextScanWouldTrust()
    {
        Add("feed.test");

        var (_, stdout) = List();

        await Assert.That(stdout).Contains("feed.test")
            .Because("the scan's remedy line promises that adding the host it names lets the next run see it");
    }
}
