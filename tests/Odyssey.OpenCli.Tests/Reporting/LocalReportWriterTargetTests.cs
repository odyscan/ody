using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// An update report moves to a stable version the registry still offers: which new versions it leaves out and
/// which it keeps.
/// </summary>
public sealed class LocalReportWriterTargetTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_PrereleasesAfterTheNewestStable_MovesToTheStableAndLeavesThemOut()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Newtonsoft.Json", "13.0.1", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(
            NewVersions(entry.Id, "13.0.1", "13.0.2", "13.0.3", "14.0.1-beta1", "14.0.1-beta2"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("13.0.3");
        var markdown = row.ToMarkdown();
        await Assert.That(markdown).Contains("### 13.0.2");
        await Assert.That(markdown).DoesNotContain("14.0.1-beta");
    }

    [Test]
    public async Task WriteReportsAsync_PrereleaseBelowTheNewestStableFromAStableVersion_LeavesItOut()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "1.9.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(NewVersions(entry.Id, "1.9.0", "2.0.0-rc.1", "2.0.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("2.0.0");
        await Assert.That(row.ToMarkdown()).DoesNotContain("2.0.0-rc.1");
    }

    [Test]
    public async Task WriteReportsAsync_PrereleaseBelowTheNewestStableFromAPrerelease_KeepsItForItsNotes()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "2.0.0-beta.1", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(
            NewVersions(entry.Id, "2.0.0-beta.1", "2.0.0-rc.1", "2.0.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("2.0.0");
        await Assert.That(row.ToMarkdown()).Contains("### 2.0.0-rc.1");
    }

    [Test]
    public async Task WriteReportsAsync_PatchOnAnOldLineReleasedAfterANewerMajor_MovesToTheHighestStable()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "express", "4.21.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(
            NewVersions(entry.Id, "4.21.0", "5.0.0-rc.1", "5.0.0", "4.22.1"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("5.0.0");
        var markdown = row.ToMarkdown();
        await Assert.That(markdown).DoesNotContain("5.0.0-rc.1");
        await Assert.That(markdown).Contains("### 4.22.1");
    }

    [Test]
    [Arguments("8.4.0", "8.5.0-beta.1")]
    [Arguments("2.0.0-rc.1", "2.0.0-rc.2")]
    public async Task WriteReportsAsync_OnlyNewPrereleases_WritesTheCurrentVersionReportAndNoUpdate(string current, string prerelease)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", current, "src/App.csproj");
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([new SecurityAdvisory("X", "HIGH", null, "", "", "")]));
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(NewVersions(entry.Id, current, prerelease), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().IsCurrentVersionReport).IsTrue();
    }

    [Test]
    [Arguments(RegistryStanding.Delisted)]
    [Arguments(RegistryStanding.Removed)]
    public async Task WriteReportsAsync_NewestVersionWithdrawn_MovesToTheNewestOfferedStable(RegistryStanding withdrawn)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(
            NewVersionsWithStanding(entry.Id, "8.4.0", ("8.6.0", withdrawn), "8.5.0", "8.6.0-beta.1", "8.6.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.5.0");
        await Assert.That(row.ToMarkdown()).DoesNotContain("### 8.6.0");
    }

    [Test]
    [Arguments(RegistryStanding.Delisted)]
    [Arguments(RegistryStanding.Removed)]
    public async Task WriteReportsAsync_OnlyNewVersionWithdrawn_WritesTheCurrentVersionReportAndNoUpdate(RegistryStanding withdrawn)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([new SecurityAdvisory("X", "HIGH", null, "", "", "")]));
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(
            NewVersionsWithStanding(entry.Id, "8.4.0", ("8.5.0", withdrawn), "8.5.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().IsCurrentVersionReport).IsTrue();
    }

    [Test]
    [Arguments(RegistryStanding.Delisted)]
    [Arguments(RegistryStanding.Removed)]
    public async Task WriteReportsAsync_OnlyNewVersionWithdrawnAndCurrentClean_WritesNoRow(RegistryStanding withdrawn)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            NewVersionsWithStanding(entry.Id, "8.4.0", ("8.5.0", withdrawn), "8.5.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    [Arguments(RegistryStanding.Delisted)]
    [Arguments(RegistryStanding.Removed)]
    public async Task WriteReportsAsync_WithdrawnVersionBelowTheTarget_KeepsItForItsNotes(RegistryStanding withdrawn)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(
            NewVersionsWithStanding(entry.Id, "8.4.0", ("8.5.0", withdrawn), "8.5.0", "8.6.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.6.0");
        await Assert.That(row.ToMarkdown()).Contains("### 8.5.0");
    }
}
