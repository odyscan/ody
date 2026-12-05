using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.Orchestration.Scanning;
using Odyssey.Tests.Common;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// <see cref="LocalReportWriterTests"/> for the advisory check on an update: found, clean, unavailable or failed,
/// and what it carries.
/// </summary>
public sealed class LocalReportWriterAdvisoryTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_FloatingAdvisoryUnavailable_WritesAndFlagsNotChecked()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));

        var result = await writer.WriteReportsAsync(
            SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Suppressed).IsEqualTo(0);
        await Assert.That(result.NotChecked).IsEqualTo(1)
            .Because("a written report must not imply a clean check, and every offline run and every private-feed "
                + "package lands here");
    }

    [Test]
    public async Task WriteReportsAsync_UncheckedUpdate_KeepsTheStandingAdvisoryNotice()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.4.0", advisory: true);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows.Select(r => r.ToVersion)).IsEquivalentTo(["8.4.0", "8.5.0"])
            .Because("an earlier online scan found 8.4.0 vulnerable, and this offline scan cannot re-check, so the "
                + "notice stays");
    }

    [Test]
    public async Task WriteReportsAsync_FloatingAdvisoryUnavailableRescan_StillFlagsNotChecked()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);
        var second = await writer.WriteReportsAsync(
            SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(second.Written).IsEqualTo(0);
        await Assert.That(second.NotChecked).IsEqualTo(1)
            .Because("the row already exists, but the summary must still say the version was not checked");
        await Assert.That(second.Suppressed).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_ProviderThrows_SuppressesAsNotCheckedInsteadOfFailingTheScan()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Throwing);

        var result = await writer.WriteReportsAsync(
            SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.NotChecked).IsEqualTo(1)
            .Because("a provider bug costs this integration its check, not the whole scan, and never reads as clean");
        await Assert.That(result.Suppressed).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_ProviderTimesOut_SuppressesAsNotCheckedInsteadOfFailingTheScan()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(
            new FakeSecurityAdvisoryProvider(AdvisoryLookup.Clean, new TaskCanceledException("Simulated timeout.")));

        var result = await writer.WriteReportsAsync(
            SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.NotChecked).IsEqualTo(1)
            .Because("HttpClient reports its own timeout as a TaskCanceledException, though the caller did not cancel");
        await Assert.That(result.Suppressed).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_ScanCancelledDuringTheLookup_LetsTheCancelThrough()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        using var cts = new CancellationTokenSource();
        var logger = new CapturingLogger<IntegrationAdvisoryCheck>();
        var writer = _fixture.CreateWriter(new CancellingAdvisoryProvider(cts), advisoryLogger: logger);

        await Assert.That(async () => await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), cts.Token))
            .Throws<OperationCanceledException>()
            .Because("a cancel the caller asked for stops the scan; it is not a failed check to report as not checked");
        await Assert.That(logger.Warnings).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_NotFrozenClean_QueriesAdvisoriesAndWritesUpdate()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Clean);
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(0);
        await Assert.That(provider.LastQuery).IsNotNull();
    }

    [Test]
    public async Task WriteReportsAsync_NotFrozenVulnerable_SurfacesAdvisoryOnUpdate()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        var provider = new FakeSecurityAdvisoryProvider(
            AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "HIGH", null, "", "8.5.0", "u")]));
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(0);
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToMarkdown()).Contains("CVE-1");
    }

    [Test]
    public async Task WriteReportsAsync_UpdateFromAVulnerableVersion_GradesTheWorseOfTheDiffAndTheAdvisory()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
            AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "CRITICAL", null, "", "8.4.1", "u")])));

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.4.1"), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().Severity).IsEqualTo("Critical")
            .Because("a patch release fixing a critical CVE is graded by the CVE, not by the size of the patch");
    }

    [Test]
    public async Task WriteReportsAsync_UnavailableRescanOfAVulnerableVersion_KeepsTheAdvisoryAndItsGrade()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
                AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "CRITICAL", null, "", "8.4.1", "u")])))
            .WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.4.1"), CancellationToken.None);
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable))
            .WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.4.2"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.4.2");
        await Assert.That(row.CarriesAdvisory).IsTrue()
            .Because("an offline re-scan finding a newer version keeps what an online scan confirmed");
        await Assert.That(row.Severity).IsEqualTo("Critical");
    }

    [Test]
    public async Task WriteReportsAsync_UnavailableScanBesideACurrentVersionReport_CarriesNothingFromIt()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
                AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "CRITICAL", null, "", "", "u")])))
            .WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable))
            .WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.4.1"), CancellationToken.None);

        var update = (await _fixture.RowsAsync(entry.Id)).Single(r => r.ToVersion == "8.4.1");
        await Assert.That(update.CarriesAdvisory).IsFalse()
            .Because("an update carries advisories from the update it replaces, never from the current-version report");
    }

    [Test]
    public async Task WriteReportsAsync_UnavailableScanBesideACurrentVersionReport_KeepsItsAdvisoryAndGrade()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
                AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "HIGH", null, "", "", "u")])))
            .WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);
        var result = await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable))
            .WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.4.1"), CancellationToken.None);

        var currentVersionRow = (await _fixture.RowsAsync(entry.Id)).Single(r => r.IsCurrentVersionReport);
        await Assert.That(currentVersionRow.CarriesAdvisory).IsTrue()
            .Because("the update carries nothing from it, so the current-version report keeps the advisory and counts "
                + "it");
        await Assert.That(currentVersionRow.Severity).IsEqualTo("High");
        await Assert.That(result.Vulnerable).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_UnavailableScanCarryingOnlySomeOfTheStatedAdvisories_KeepsTheCurrentVersionReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", advisory: true);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([
                new SecurityAdvisory("GHSA-stale", "HIGH", null, "", "", "u"),
                new SecurityAdvisory("CVE-1", "CRITICAL", null, "", "", "u"),
            ])))
            .WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable))
            .WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.6.0"), CancellationToken.None);

        var currentVersionRow = (await _fixture.RowsAsync(entry.Id)).Single(r => r.IsCurrentVersionReport);
        await Assert.That(currentVersionRow.Content.SecurityAdvisories.Select(a => a.Id))
            .IsEquivalentTo(["GHSA-stale", "CVE-1"])
            .Because("the update carries only what the update it replaces stated, so an advisory published since stays "
                + "on the current-version report");
        await Assert.That(currentVersionRow.Severity).IsEqualTo("Critical");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenUnavailableScanBesideACurrentVersionReport_KeepsTheOverride()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
                AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "HIGH", null, "", "", "u")])))
            .WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);
        var result = await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable))
            .WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.4.1"), CancellationToken.None);

        var currentVersionRow = (await _fixture.RowsAsync(entry.Id)).Single(r => r.IsCurrentVersionReport);
        await Assert.That(currentVersionRow.IsSuppressed).IsFalse();
        await Assert.That(currentVersionRow.CarriesAdvisory).IsTrue();
        await Assert.That(result.Overrides).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_CleanScanBesideACurrentVersionReport_RetiresIt()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
                AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "HIGH", null, "", "", "u")])))
            .WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Clean))
            .WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.4.1"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.4.1")
            .Because("a clean check is evidence the advisory was withdrawn, beside a newer version as anywhere else");
    }

    [Test]
    public async Task WriteReportsAsync_CheckedUpdateCarryingTheAdvisory_RetiresTheAdvisoryOnlyNotice()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.4.0");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
            AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "HIGH", null, "", "8.5.0", "u")])));

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.5.0")
            .Because("the update carries the advisory, so a separate notice would list the integration twice");
    }

    /// <summary>Cancels the scan, then throws as a provider does when its own call sees the cancel.</summary>
    private sealed class CancellingAdvisoryProvider(CancellationTokenSource cts) : ISecurityAdvisoryProvider
    {
        public async Task<AdvisoryLookup> GetAdvisoriesAsync(
            string ecosystem, string identifier, string version, Guid? integrationId, CancellationToken cancellationToken)
        {
            await cts.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
            return AdvisoryLookup.Clean;
        }
    }
}
