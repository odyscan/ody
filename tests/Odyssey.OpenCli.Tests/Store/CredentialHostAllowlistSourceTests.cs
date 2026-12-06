using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class CredentialHostAllowlistSourceTests : IDisposable
{
    private const int Https = 443;

    private readonly string _home;

    public CredentialHostAllowlistSourceTests()
    {
        _home = Path.Combine(Path.GetTempPath(), "odyssey-trusted-hosts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_home);
    }

    public void Dispose()
    {
        if (Directory.Exists(_home))
        {
            Directory.Delete(_home, recursive: true);
        }
    }

    private void WriteTrustedHosts(string contents)
    {
        var path = CredentialHostAllowlistSource.ResolvePath(_home);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
    }

    private static Func<string, string?> Env(string? value) =>
        name => name == CredentialHostAllowlistSource.EnvironmentVariableName ? value : null;

    [Test]
    [Arguments("ODY_ALLOWED_CREDENTIAL_HOSTS", true)]
    [Arguments("ODYSSEY_ALLOWED_CREDENTIAL_HOSTS", false)]
    public async Task Compose_ReadsOnlyTheDocumentedVariable(string variable, bool trusted)
    {
        var allowlist = CredentialHostAllowlistSource.Compose(
            homeDirectory: _home, environmentLookup: name => name == variable ? "artifactory.corp" : null);

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsEqualTo(trusted);
    }

    [Test]
    public async Task Compose_WithNoSourceAtAll_TrustsNothing()
    {
        var allowlist = CredentialHostAllowlistSource.Compose(
            homeDirectory: _home, environmentLookup: Env(null));

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsFalse();
    }

    [Test]
    public async Task Compose_WithNoTrustedHostsFile_IsAnEmptyAllowlistNotAnError()
    {
        var allowlist = CredentialHostAllowlistSource.Compose(
            ["artifactory.corp"], homeDirectory: _home, environmentLookup: Env(null));

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
    }

    [Test]
    public async Task Compose_ReadsTheTrustedHostsFile()
    {
        WriteTrustedHosts("artifactory.corp\n");

        var allowlist = CredentialHostAllowlistSource.Compose(
            homeDirectory: _home, environmentLookup: Env(null));

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
    }

    [Test]
    public async Task Compose_IgnoresCommentsAndBlankLinesInTheFile()
    {
        WriteTrustedHosts("""
            # corporate feeds

            artifactory.corp

            # nothing below here
            """);

        var allowlist = CredentialHostAllowlistSource.Compose(
            homeDirectory: _home, environmentLookup: Env(null));

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
    }

    [Test]
    public async Task Compose_KeepsTheValidEntriesWhenTheFileHasAnUnparsableLine()
    {
        WriteTrustedHosts("""
            *.corp
            artifactory.corp
            """);

        var allowlist = CredentialHostAllowlistSource.Compose(
            homeDirectory: _home, environmentLookup: Env(null));

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
        await Assert.That(allowlist.Allows("other.corp", Https)).IsFalse();
    }

    [Test]
    public async Task Compose_ReadsTheCommaSeparatedEnvironmentVariable()
    {
        var allowlist = CredentialHostAllowlistSource.Compose(
            homeDirectory: _home, environmentLookup: Env("artifactory.corp, nexus.corp"));

        await Assert.That(allowlist.Allows("artifactory.corp", Https)).IsTrue();
        await Assert.That(allowlist.Allows("nexus.corp", Https)).IsTrue();
    }

    [Test]
    public async Task Compose_MergesAllThreeSources()
    {
        WriteTrustedHosts("fromfile.corp");

        var allowlist = CredentialHostAllowlistSource.Compose(
            ["fromflag.corp"], homeDirectory: _home, environmentLookup: Env("fromenv.corp"));

        await Assert.That(allowlist.Allows("fromfile.corp", Https)).IsTrue();
        await Assert.That(allowlist.Allows("fromenv.corp", Https)).IsTrue();
        await Assert.That(allowlist.Allows("fromflag.corp", Https)).IsTrue();
    }

    [Test]
    public async Task Compose_SchemeQualifiedEntry_PermitsCleartextToThatHostOnly()
    {
        var allowlist = CredentialHostAllowlistSource.Compose(
            homeDirectory: _home, environmentLookup: Env("http://nexus.corp:8081, artifactory.corp"));

        await Assert.That(allowlist.PermitsCleartext("nexus.corp", 8081)).IsTrue();
        await Assert.That(allowlist.PermitsCleartext("artifactory.corp", Https)).IsFalse();
    }

    [Test]
    public async Task ResolvePath_WithNoHomeDirectory_IsEmptyRatherThanARelativePath()
    {
        await Assert.That(CredentialHostAllowlistSource.ResolvePath(string.Empty)).IsEmpty()
            .Because("an empty home must not resolve to a trusted-hosts file in whatever the working directory is");
    }

    [Test]
    public async Task Compose_WithNoHomeDirectory_StillReadsTheOtherTwoSources()
    {
        var allowlist = CredentialHostAllowlistSource.Compose(
            ["fromflag.corp"], homeDirectory: string.Empty, environmentLookup: Env("fromenv.corp"));

        await Assert.That(allowlist.Allows("fromflag.corp", Https)).IsTrue();
        await Assert.That(allowlist.Allows("fromenv.corp", Https)).IsTrue();
    }

    [Test]
    public async Task Compose_WhenTheTrustedHostsPathIsNotAReadableFile_StillAppliesTheOtherSources()
    {
        var directoryWhereTheFileShouldBe = CredentialHostAllowlistSource.ResolvePath(_home);
        Directory.CreateDirectory(directoryWhereTheFileShouldBe);

        var allowlist = CredentialHostAllowlistSource.Compose(
            ["fromflag.corp"], logger: null, _home, Env("fromenv.corp"));

        await Assert.That(allowlist.Allows("fromflag.corp", Https)).IsTrue();
        await Assert.That(allowlist.Allows("fromenv.corp", Https)).IsTrue();
    }
}
