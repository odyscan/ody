using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// <see cref="LocalReportWriterWithoutTransitionsTests"/> for a registry standing or a deprecation on the current
/// version: written, graded and retired.
/// </summary>
public sealed class LocalReportWriterCurrentVersionFindingTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_RemovedOnFloatingIntegration_WritesACriticalCurrentVersionRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(0)
            .Because("a removal is not an advisory, so it is not counted as vulnerable");

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.FromVersion).IsEqualTo("1.3.0");
        await Assert.That(row.ToVersion).IsEqualTo("1.3.0");
        await Assert.That(row.Severity).IsEqualTo("Critical");
        await Assert.That(row.IsSuppressed).IsFalse();
        await Assert.That(row.Content.Standing).IsEqualTo(RegistryStanding.Removed);
        await Assert.That(row.ToMarkdown()).Contains("Version 1.3.0 is no longer available from its registry.");
        await Assert.That(row.ToMarkdown()).Contains("## ⚠ Registry standing — version removed");
    }

    [Test]
    public async Task WriteReportsAsync_AProjectOnAnotherVersion_IsNotNamedOnTheCurrentVersionReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Newtonsoft.Json", "13.0.3", "a/a.csproj");
        await _fixture.LocalStore.ReplaceOccurrencesAsync(
            entry.Id,
            [Occurrence("a/a.csproj", "13.0.3"), Occurrence("b/b.csproj", "13.0.1"), Occurrence("c/c.csproj", "12.0.1")],
            CancellationToken.None);
        await _fixture.OtherVersions.ReplaceAsync(
            DiscoveryFilter.None,
            [new TransitivePackageRecord("nuget", "newtonsoft.json", "13.0.1", ["b/b.csproj"], string.Empty)],
            ["nuget"],
            UnreadSources.None,
            CancellationToken.None);

        await _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "13.0.3") with { Standing = Standing("13.0.3", RegistryStanding.Removed) },
            CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.Content.ManifestPaths).IsEquivalentTo(["a/a.csproj", "c/c.csproj"])
            .Because("the lock file of c resolves the current version, so its minimum is not another version");

        OccurrenceRecord Occurrence(string path, string version) =>
            new() { IntegrationId = entry.Id, ManifestPath = path, ResolvedVersion = version, IsFrozen = false };
    }

    [Test]
    public async Task WriteReportsAsync_DelistedOnFrozenIntegration_WritesASuppressedMediumRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "8.4.0") with { Standing = Standing("8.4.0", RegistryStanding.Delisted) },
            CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(0).Because("the version still installs, so the freeze holds");
        await Assert.That(result.Suppressed).IsEqualTo(1);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsSuppressed).IsTrue().Because("the row is kept, so a later removal re-grades it");
        await Assert.That(row.Severity).IsEqualTo("Medium");
        await Assert.That(row.Content.Standing).IsEqualTo(RegistryStanding.Delisted);
    }

    [Test]
    public async Task WriteReportsAsync_DeprecatedOnFloatingIntegration_WritesAMediumRowStatingIt()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "request", "2.88.2", "package.json");
        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: "request has been deprecated");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "2.88.2"),
            CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsCurrentVersionReport).IsTrue();
        await Assert.That(row.IsSuppressed).IsFalse();
        await Assert.That(row.Severity).IsEqualTo("Medium");
        await Assert.That(row.Content.Deprecation).IsEqualTo("2.88.2 is deprecated by its registry: request has been deprecated");
        await Assert.That(row.ToMarkdown()).Contains("deprecated by its registry: request has been deprecated");
    }

    [Test]
    public async Task WriteReportsAsync_DeprecatedOnFrozenIntegration_WritesASuppressedRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "request", "2.88.2", "package.json", isFrozen: true);
        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: "");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "2.88.2"),
            CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(1);
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsSuppressed).IsTrue();
        await Assert.That(row.Severity).IsEqualTo("Medium");
    }

    [Test]
    public async Task WriteReportsAsync_DeprecationLifted_RetiresTheCurrentVersionRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "request", "2.88.2", "package.json");
        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: "gone");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        await writer.WriteReportsAsync(ReportContexts.WithoutTransitions(entry.Id, "2.88.2"), CancellationToken.None);

        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: null);
        await writer.WriteReportsAsync(ReportContexts.WithoutTransitions(entry.Id, "2.88.2"), CancellationToken.None);

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_DeprecationLiftedWhileTheAdvisoryCheckIsUnavailable_RetiresTheRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "request", "2.88.2", "package.json");
        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: "gone");
        await _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "2.88.2"),
            CancellationToken.None);

        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: null);
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable)).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "2.88.2"),
            CancellationToken.None);

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty()
            .Because("a lifted deprecation says nothing about advisories, so it retires its row whether or not the "
                + "check ran");
    }

    [Test]
    public async Task WriteReportsAsync_DeprecationLiftedOnARowCarryingAnAdvisory_KeepsItWhileTheCheckIsUnavailable()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "request", "2.88.2", "package.json");
        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: "gone");
        var advisory = new SecurityAdvisory("GHSA-x", "HIGH", null, "bad", "", "");
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory]))).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "2.88.2"),
            CancellationToken.None);

        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: null);
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable)).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "2.88.2"),
            CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().CarriesAdvisory).IsTrue()
            .Because("the advisory on the same row was not re-checked, so the row keeps standing on it");
    }

    [Test]
    public async Task WriteReportsAsync_RemovedOnFrozenIntegration_PiercesTheFreeze()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(0);
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().IsSuppressed).IsFalse();
    }

    [Test]
    public async Task WriteReportsAsync_StandingBackToOffered_RetiresTheCurrentVersionRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);
        var second = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Offered) },
            CancellationToken.None);

        await Assert.That(second.Written).IsEqualTo(0);
        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_StandingBackToOfferedWhileTheAdvisoryCheckIsUnavailable_RetiresTheRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        await _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable)).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Offered) },
            CancellationToken.None);

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty()
            .Because("`offered` says nothing about advisories, so it retires the row whether or not the check ran");
    }

    [Test]
    public async Task WriteReportsAsync_StandingBackToOfferedOnAnOfflineScan_RetiresTheRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with
            {
                Online = false,
                Standing = Standing("1.3.0", RegistryStanding.Offered),
            },
            CancellationToken.None);

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_OfflineScanConcludedNothingAboutTheVersion_KeepsTheCurrentVersionRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with
            {
                Online = false,
                Standing = Standing("1.4.0", RegistryStanding.Offered),
            },
            CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().Content.Standing).IsEqualTo(RegistryStanding.Removed);
    }

    [Test]
    [Arguments("1.3.0", "the workspace still runs 1.3.0, so the stated advisory rewrites the row anyway")]
    [Arguments("1.4.0", "the advisory on the row was not re-checked, so the row keeps standing on it")]
    public async Task WriteReportsAsync_StandingBackToOfferedOnARowCarryingAnAdvisory_KeepsItWhileTheCheckIsUnavailable(
        string runsNow, string reason)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var advisory = new SecurityAdvisory("GHSA-x", "HIGH", null, "bad", "", "");
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory]))).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable)).WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, runsNow) with { Standing = Standing("1.3.0", RegistryStanding.Offered) },
            CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.FromVersion).IsEqualTo("1.3.0");
        await Assert.That(row.CarriesAdvisory).IsTrue().Because(reason);
    }

    [Test]
    public async Task WriteReportsAsync_ScanConcludedNothingAboutTheVersion_KeepsTheCurrentVersionRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        var second = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.4.0", RegistryStanding.Offered) },
            CancellationToken.None);

        await Assert.That(second.Written).IsEqualTo(0);
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.Content.Standing).IsEqualTo(RegistryStanding.Removed)
            .Because("a failed source or a partial list is no evidence the version came back");
    }

    [Test]
    public async Task WriteReportsAsync_RemovedWithNoAdvisoryCheck_StillWritesTheRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Online = false, Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1)
            .Because("standing comes from the scan's own registry listing, not from OSV");
        await Assert.That(result.NotChecked).IsEqualTo(1);
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().Severity).IsEqualTo("Critical");
    }

    [Test]
    public async Task WriteReportsAsync_AdvisoryAndRemoved_WriteOneRowCarryingBoth()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var advisory = new SecurityAdvisory(
            "CVE-2026-1111", "CRITICAL", null, "RCE.", string.Empty, "https://osv.dev/vulnerability/CVE-2026-1111");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));

        var result = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(1);

        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows).HasSingleItem().Because("both facts grade the same version, so they share the key");
        var row = rows.Single();
        await Assert.That(row.Severity).IsEqualTo("Critical");
        var markdown = row.ToMarkdown();
        await Assert.That(markdown).Contains("CVE-2026-1111");
        await Assert.That(markdown).Contains("Version 1.3.0 is no longer available from its registry.");
    }

    [Test]
    public async Task WriteReportsAsync_UnavailableRescanOfADelistedVersion_KeepsTheConfirmedAdvisory()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var advisory = new SecurityAdvisory(
            "CVE-2026-1111", "CRITICAL", null, "RCE.", string.Empty, "https://osv.dev/vulnerability/CVE-2026-1111");
        var delisted = Standing("1.3.0", RegistryStanding.Delisted);

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])))
            .WriteReportsAsync(ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = delisted }, CancellationToken.None);
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable))
            .WriteReportsAsync(ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = delisted }, CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.CarriesAdvisory).IsTrue()
            .Because("the re-scan rebuilds the row, and a check that never ran must not erase the advisory an earlier "
                + "online scan confirmed");
        await Assert.That(row.Severity).IsEqualTo("Critical");
        await Assert.That(row.ToMarkdown()).Contains("CVE-2026-1111");
    }

    [Test]
    public async Task WriteReportsAsync_DelistedOnFloatingIntegration_WritesASurfacedMediumRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Delisted) },
            CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(0);
        await Assert.That(result.Suppressed).IsEqualTo(0);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsSuppressed).IsFalse();
        await Assert.That(row.Severity).IsEqualTo("Medium")
            .Because("a delisted version still installs, so it surfaces without the removal's alarm");
        await Assert.That(row.Content.Standing).IsEqualTo(RegistryStanding.Delisted);
        await Assert.That(row.ToMarkdown()).Contains("## Registry standing — version delisted");
    }

    [Test]
    public async Task WriteReportsAsync_CleanCheckOnANewerVersion_KeepsTheDeprecationRowOfTheOldOne()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "request", "3.0.0", "package.json");
        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: "request has been deprecated");
        await _fixture.StoreNpmVersionAsync(entry.Id, "3.0.0", deprecated: null);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        await writer.WriteReportsAsync(ReportContexts.WithoutTransitions(entry.Id, "2.88.2"), CancellationToken.None);

        await writer.WriteReportsAsync(ReportContexts.WithoutTransitions(entry.Id, "3.0.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.FromVersion).IsEqualTo("2.88.2");
        await Assert.That(row.CarriesDeprecation).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_RemovedWithNoAdvisory_SummaryStatesOnlyTheStanding()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().Content.Report.Summary)
            .IsEqualTo("Version 1.3.0 is no longer available from its registry.");
    }
}
