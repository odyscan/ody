using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class TrustedHostsFileTests : IDisposable
{
    private readonly TempRepo _temp = new();

    private string _home => _temp.Root;

    public void Dispose() => _temp.Dispose();

    private TrustedHostsFile CreateFile() => new(NullLogger.Instance, _home);

    private void WriteExisting(string contents) =>
        File.WriteAllText(EnsureDirectory(), contents);

    private string EnsureDirectory()
    {
        var path = CredentialHostAllowlistSource.ResolvePath(_home);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private string ReadRaw() => File.ReadAllText(CredentialHostAllowlistSource.ResolvePath(_home));

    [Test]
    public async Task Add_WhenNoFileExists_CreatesItWithTheEntry()
    {
        var outcome = CreateFile().Add("artifactory.corp");

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.Added);
        await Assert.That(CreateFile().Entries).Contains("artifactory.corp");
    }

    [Test]
    public async Task Add_PreservesCommentsBlankLinesAndOrdering()
    {
        WriteExisting("# corporate feeds\n\nnexus.corp\n");

        CreateFile().Add("artifactory.corp");

        var lines = ReadRaw().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        await Assert.That(lines[0]).IsEqualTo("# corporate feeds")
            .Because("people annotate the file, and rewriting it from the parsed set would drop their notes");
        await Assert.That(lines[1]).IsEqualTo(string.Empty);
        await Assert.That(lines[2]).IsEqualTo("nexus.corp");
        await Assert.That(lines).Contains("artifactory.corp");
    }

    [Test]
    public async Task Add_AnEntryAlreadyPresent_ChangesNothing()
    {
        WriteExisting("artifactory.corp\n");

        var outcome = CreateFile().Add("artifactory.corp");

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.AlreadyPresent);
        await Assert.That(CreateFile().Entries).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Add_TheSameHostSpeltDifferently_IsRecognisedAsAlreadyPresent()
    {
        WriteExisting("artifactory.corp\n");

        var outcome = CreateFile().Add("ARTIFACTORY.corp.");

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.AlreadyPresent)
            .Because("entries match on the canonical host, not the text, so two spellings do not become two lines");
    }

    [Test]
    public async Task Add_APortQualifiedEntry_IsDistinctFromTheBareHost()
    {
        WriteExisting("nexus.corp:8081\n");

        var outcome = CreateFile().Add("nexus.corp");

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.Added)
            .Because("a bare host approves every port and a host:port entry one, so they are different grants");
    }

    [Test]
    [Arguments("*.corp")]
    [Arguments("https://feeds.corp/api/npm")]
    [Arguments("ftp://feeds.corp")]
    [Arguments("user:pass@feeds.corp")]
    public async Task Add_AnEntryTheGrammarRefuses_IsRejectedAndNothingIsWritten(string entry)
    {
        var outcome = CreateFile().Add(entry);

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.Invalid);
        await Assert.That(File.Exists(CredentialHostAllowlistSource.ResolvePath(_home))).IsFalse();
    }

    [Test]
    public async Task Remove_DropsOnlyTheMatchingEntryAndLeavesTheRestAlone()
    {
        WriteExisting("# corporate feeds\nnexus.corp\nartifactory.corp\n");

        var outcome = CreateFile().Remove("nexus.corp");

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.Removed);
        var lines = ReadRaw().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        await Assert.That(lines).Contains("# corporate feeds");
        await Assert.That(lines).Contains("artifactory.corp");
        await Assert.That(lines).DoesNotContain("nexus.corp");
    }

    [Test]
    public async Task Remove_AnEntryThatIsNotThere_ReportsNotFound()
    {
        WriteExisting("artifactory.corp\n");

        var outcome = CreateFile().Remove("nexus.corp");

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.NotFound);
        await Assert.That(CreateFile().Entries).Contains("artifactory.corp");
    }

    [Test]
    public async Task Remove_WhenNoFileExists_ReportsNotFound()
    {
        var outcome = CreateFile().Remove("nexus.corp");

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.NotFound);
    }

    [Test]
    public async Task Entries_SkipsCommentsAndBlankLines()
    {
        WriteExisting("# corporate feeds\n\nartifactory.corp\n\n# and nothing else\n");

        await Assert.That(CreateFile().Entries).IsEquivalentTo(new[] { "artifactory.corp" });
    }

    [Test]
    public async Task Add_ToAnLfFile_LeavesEveryExistingLineEndingAlone()
    {
        WriteExisting("# corporate feeds\nnexus.corp\n");

        CreateFile().Add("artifactory.corp");

        var raw = ReadRaw();
        await Assert.That(raw).DoesNotContain("\r\n")
            .Because("writing Environment.NewLine would make one added host a whole-file diff on Windows");
        await Assert.That(raw).IsEqualTo("# corporate feeds\nnexus.corp\nartifactory.corp\n");
    }

    [Test]
    public async Task Add_ToACrlfFile_KeepsUsingCrlf()
    {
        WriteExisting("nexus.corp\r\n");

        CreateFile().Add("artifactory.corp");

        await Assert.That(ReadRaw()).IsEqualTo("nexus.corp\r\nartifactory.corp\r\n");
    }

    [Test]
    public async Task Add_ToAFileWithNoFinalNewline_DoesNotSwallowTheNewEntry()
    {
        WriteExisting("nexus.corp");

        CreateFile().Add("artifactory.corp");

        await Assert.That(CreateFile().Entries).IsEquivalentTo(new[] { "nexus.corp", "artifactory.corp" })
            .Because("appending onto an unterminated last line would merge two hosts into one invalid entry");
    }

    [Test]
    public async Task Remove_PreservesTheLineEndingsOfTheLinesItKeeps()
    {
        WriteExisting("# corporate feeds\r\nnexus.corp\r\nartifactory.corp\r\n");

        CreateFile().Remove("nexus.corp");

        await Assert.That(ReadRaw()).IsEqualTo("# corporate feeds\r\nartifactory.corp\r\n");
    }

    [Test]
    public async Task Add_LeavesNoTemporaryFileBehind()
    {
        CreateFile().Add("artifactory.corp");

        var directory = Path.GetDirectoryName(CredentialHostAllowlistSource.ResolvePath(_home))!;
        await Assert.That(Directory.GetFiles(directory, "*.tmp")).IsEmpty()
            .Because("a leftover .tmp would sit in ~/.ody looking like a second trust file");
    }

    [Test]
    [Arguments("")]
    [Arguments(null)]
    public async Task Add_WithNoHomeDirectory_ReportsItRatherThanThrowing(string? home)
    {
        var file = new TrustedHostsFile(NullLogger.Instance, home ?? string.Empty);

        await Assert.That(file.FilePath).IsEmpty().Because("a missing home happens on CI with HOME unset");
        await Assert.That(file.Add("artifactory.corp")).IsEqualTo(TrustedHostsOutcome.NoHomeDirectory);
        await Assert.That(file.Remove("artifactory.corp")).IsEqualTo(TrustedHostsOutcome.NoHomeDirectory);
    }

    [Test]
    public async Task Add_TheHttpFormOverAnExistingBareHost_IsAnUpgradeNotADuplicate()
    {
        WriteExisting("nexus.corp\n");

        var outcome = CreateFile().Add("http://nexus.corp");

        await Assert.That(outcome).IsEqualTo(TrustedHostsOutcome.Added)
            .Because("only http://host permits a credential over cleartext, so it is a different permission from host");
        await Assert.That(CreateFile().PermitsCleartext("nexus.corp")).IsTrue();
    }

    [Test]
    public async Task Add_TheBareHostOverAnExistingHttpEntry_IsAlreadyGrantedAndStillPermitsCleartext()
    {
        WriteExisting("http://nexus.corp\n");

        var file = CreateFile();

        await Assert.That(file.Add("nexus.corp")).IsEqualTo(TrustedHostsOutcome.AlreadyPresent)
            .Because("the bare form grants less, so nothing is written");
        await Assert.That(file.PermitsCleartext("nexus.corp")).IsTrue();
    }

    [Test]
    public async Task Add_TheSameHttpEntryTwice_IsAlreadyPresent()
    {
        WriteExisting("http://nexus.corp\n");

        await Assert.That(CreateFile().Add("http://nexus.corp")).IsEqualTo(TrustedHostsOutcome.AlreadyPresent);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Add_AnEmptyOrBlankEntry_IsRefusedByTheGrammar(string entry)
    {
        await Assert.That(CreateFile().Add(entry)).IsEqualTo(TrustedHostsOutcome.Invalid)
            .Because("the command coerces a missing argument to string.Empty, so this reaches the grammar in practice");
        await Assert.That(File.Exists(CredentialHostAllowlistSource.ResolvePath(_home))).IsFalse();
    }

    [Test]
    public async Task Remove_MatchesTheSameHostSpeltDifferently()
    {
        WriteExisting("artifactory.corp\n");

        await Assert.That(CreateFile().Remove("ARTIFACTORY.corp.")).IsEqualTo(TrustedHostsOutcome.Removed);
        await Assert.That(CreateFile().Entries).IsEmpty();
    }

    [Test]
    public async Task Remove_DropsTheHttpFormWhenAskedForTheBareHost()
    {
        WriteExisting("http://nexus.corp\n");

        await Assert.That(CreateFile().Remove("nexus.corp")).IsEqualTo(TrustedHostsOutcome.Removed);
        await Assert.That(CreateFile().PermitsCleartext("nexus.corp")).IsFalse()
            .Because("removal is about the host, so the cleartext line goes too");
    }

    [Test]
    public async Task Add_WhenTheFileCannotBeWritten_ReportsIoFailureRatherThanThrowing()
    {
        var path = CredentialHostAllowlistSource.ResolvePath(_home);
        Directory.CreateDirectory(path);

        await Assert.That(CreateFile().Add("artifactory.corp")).IsEqualTo(TrustedHostsOutcome.IoFailure)
            .Because("a directory where the file belongs stands in for a read-only or locked file");
        await Assert.That(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp")).IsEmpty()
            .Because("the half-finished write must not survive as a second file in ~/.ody");
    }

    [Test]
    public async Task Entries_WhenTheFileCannotBeRead_IsEmptyRatherThanThrowing()
    {
        var path = CredentialHostAllowlistSource.ResolvePath(_home);
        Directory.CreateDirectory(path);

        await Assert.That(CreateFile().Entries).IsEmpty();
    }
}
