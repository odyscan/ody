using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.Orchestration.Scanning;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// <see cref="LocalReportWriterTests"/> for the current-version pass, which writes reports without transitions:
/// advisory notices, the freeze and overrides.
/// </summary>
public sealed class LocalReportWriterWithoutTransitionsTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_FrozenWithAdvisory_WritesAdvisoryOnlyNotice()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var advisory = new SecurityAdvisory("CVE-2026-9999", "CRITICAL", null, "RCE.", string.Empty, "https://osv.dev/vulnerability/CVE-2026-9999");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(1);
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsCurrentVersionReport).IsTrue();
        await Assert.That(row.ToVersion).IsEqualTo("8.4.0");
        await Assert.That(row.Severity).IsEqualTo("Critical");
        var markdown = row.ToMarkdown();
        await Assert.That(markdown).Contains("CVE-2026-9999");
        await Assert.That(markdown).Contains("No fix version reported.")
            .Because("\"not reported\", not \"none published\": the NuGet feed carries no fix version at all");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenAndClean_WritesNothing()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.NotChecked).IsEqualTo(0);
        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_RemovedOnAFrozenIntegrationOffline_PiercesTheFreezeAndReportsNotChecked()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(
            ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0") with { CheckAdvisories = false, Standing = Standing("8.4.0", RegistryStanding.Removed) },
            CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(1).Because("the removal pierces the freeze");
        await Assert.That(result.NotChecked).IsEqualTo(1)
            .Because("the check that never ran is still reported, apart from the removal");
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().IsSuppressed).IsFalse();
    }

    [Test]
    public async Task WriteReportsAsync_FrozenUnavailable_ReportsNotChecked()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.NotChecked).IsEqualTo(1);
        await Assert.That(result.Written).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_FrozenWithdrawnAdvisory_RetiresStaleOverride()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);

        await _fixture.SeedRowAsync(entry, "8.4.0", "8.4.0");

        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.Overrides).IsEqualTo(0);
        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_UnavailableCheck_KeepsTheStandingAdvisoryNotice()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.4.0");

        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));
        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(await _fixture.RowsAsync(entry.Id)).Count().IsEqualTo(1)
            .Because("an offline run is not evidence the advisory was withdrawn");
    }

    [Test]
    public async Task WriteReportsAsync_FloatingUnavailable_ReportsNotChecked()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.NotChecked).IsEqualTo(1)
            .Because("otherwise an OSV outage would read as \"0 not checked\" across the floating packages");
        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.Vulnerable).IsEqualTo(0);
        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WriteReportsAsync_BlankScanFloor_ReportsNotChecked(bool isFrozen)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen);
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable);
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(
            ReportWriteContext.WithoutTransitions(entry.Id, string.Empty),
            CancellationToken.None);

        await Assert.That(result.NotChecked).IsEqualTo(1)
            .Because("an empty version means none resolved, which is not checkable rather than clean");
        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.Vulnerable).IsEqualTo(0);
        await Assert.That(provider.LastQuery).IsNull();
    }

    [Test]
    public async Task WriteReportsAsync_NotFrozenVulnerable_WritesFloatingAdvisoryReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([new SecurityAdvisory("X", "HIGH", null, "", "", "")]));
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Vulnerable).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(0);
        await Assert.That(provider.LastQuery).IsNotNull();
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsCurrentVersionReport).IsTrue();
        await Assert.That(row.IsSuppressed).IsFalse();
    }

    [Test]
    public async Task WriteReportsAsync_NotFrozenWithdrawnAdvisory_PurgesStaleReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);

        await _fixture.SeedRowAsync(entry, "8.4.0", "8.4.0");

        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.Vulnerable).IsEqualTo(0);
        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_LowAdvisory_GradesLow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
            AdvisoryLookup.Found([new SecurityAdvisory("CVE-1", "LOW", null, "", "", "u")])));

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().Severity).IsEqualTo("Low")
            .Because("the row takes the advisory's own band, not a flat Critical");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenWithAdvisory_RemovesStaleSuppressedCopy()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);

        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", suppressed: true);

        var advisory = new SecurityAdvisory("CVE-2026-1", "HIGH", null, "RCE.", "8.4.1", "https://osv.dev/vulnerability/CVE-2026-1");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows).HasSingleItem()
            .Because("otherwise `report list --all` would show the integration twice, with different advisory status");
        await Assert.That(rows.Single().IsCurrentVersionReport).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_FrozenPrivateFeed_ReportsNotCheckedWithoutQuerying()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync(
            "nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true,
            resolvedFeedUrl: "https://artifactory.corp.local/api/nuget/v3/index.json");
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([new SecurityAdvisory("X", "HIGH", null, "", "", "")]));
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.NotChecked).IsEqualTo(1);
        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(provider.LastQuery).IsNull();
    }

    [Test]
    public async Task WriteReportsAsync_OfflineCheckDisabled_ReportsNotCheckedWithoutQuerying()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([new SecurityAdvisory("X", "HIGH", null, "", "", "")]));
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0") with { CheckAdvisories = false }, CancellationToken.None);

        await Assert.That(result.NotChecked).IsEqualTo(1);
        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(provider.LastQuery).IsNull();
    }

    [Test]
    public async Task WriteReportsAsync_Override_DoesNotDeleteSiblingPackageSuppressedReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Foo", "1.0.0", "src/App.csproj", isFrozen: true);
        var sibling = await _fixture.SeedAsync("nuget", "Foo_bar", "1.0.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "1.0.0", "2.0.0", suppressed: true);
        await _fixture.SeedRowAsync(sibling, "1.0.0", "2.0.0", suppressed: true);

        var advisory = new SecurityAdvisory("CVE-2026-2", "HIGH", null, "RCE.", "1.0.1", "https://osv.dev/vulnerability/CVE-2026-2");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "1.0.0"), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().IsCurrentVersionReport).IsTrue();
        await Assert.That((await _fixture.RowsAsync(sibling.Id)).Single().IsSuppressed).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_FloatingVulnerable_KeepsLiveUpdateReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);

        await _fixture.SeedRowAsync(entry, "8.4.0", "8.6.0");

        var provider = new FakeSecurityAdvisoryProvider(
            AdvisoryLookup.Found([new SecurityAdvisory("CVE-2026-9", "HIGH", null, "", "", "")]));
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Vulnerable).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(0);
        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows.Select(r => r.ToVersion)).IsEquivalentTo(["8.4.0", "8.6.0"])
            .Because("the live update is the upgrade to act on, so a floating advisory must not delete it");
    }

    [Test]
    public async Task WriteReportsAsync_FloatingVulnerable_RemovesOtherAdvisoryOnlyReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);

        await _fixture.SeedRowAsync(entry, "8.3.0", "8.3.0");

        var provider = new FakeSecurityAdvisoryProvider(
            AdvisoryLookup.Found([new SecurityAdvisory("CVE-2026-10", "HIGH", null, "", "", "")]));
        var writer = _fixture.CreateWriter(provider);

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.FromVersion).IsEqualTo("8.4.0");
        await Assert.That(row.IsCurrentVersionReport).IsTrue();
    }

    /// <summary>
    /// The seeded update is from an earlier scan, when 8.5.0 was still available. One carrying an advisory stays
    /// visible under the freeze, so only the override retires it.
    /// </summary>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriteReportsAsync_Override_RemovesSupersededUpdateReport(bool updateCarriesAdvisory)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);

        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", advisory: updateCarriesAdvisory);

        var advisory = new SecurityAdvisory("CVE-2026-3", "HIGH", null, "RCE.", "8.4.1", "https://osv.dev/vulnerability/CVE-2026-3");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsCurrentVersionReport).IsTrue();
    }

    [Test]
    [Arguments(false, "a floating integration has no freeze to pierce")]
    [Arguments(true, "the advisory the open row states is carried, so it still pierces the freeze")]
    public async Task WriteReportsAsync_UnavailableRescanOfAVulnerableVersion_StillCountsTheAdvisory(
        bool isFrozen, string overrideReason)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen);
        var advisory = new SecurityAdvisory("CVE-1", "HIGH", null, "", "", "u");

        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])))
            .WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);
        var result = await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable))
            .WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Overrides).IsEqualTo(isFrozen ? 1 : 0).Because(overrideReason);
        await Assert.That(result.Vulnerable).IsEqualTo(1)
            .Because("the advisory the open row states is carried, so it still counts");
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.CarriesAdvisory).IsTrue();
        await Assert.That(row.IsSuppressed).IsFalse();
    }

    [Test]
    public async Task WriteReportsAsync_UnknownIntegrationWithoutTransitions_ReturnsNone()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var provider = FakeSecurityAdvisoryProvider.Clean;
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(
            ReportWriteContext.WithoutTransitions(Guid.NewGuid(), "1.0.0"), CancellationToken.None);

        await Assert.That(result).IsEqualTo(ReportWriteResult.None);
        await Assert.That(provider.LastQuery).IsNull();
    }

    [Test]
    public async Task WriteReportsAsync_FrozenCleanWithNoRow_CountsNoSuppression()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_FloatingVulnerable_RetiresASuppressedUpdateFromAnotherVersion()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        await _fixture.SeedRowAsync(entry, "8.3.0", "8.5.0", suppressed: true);
        var advisory = new SecurityAdvisory("CVE-2026-3", "HIGH", null, "RCE.", "8.4.1", "https://osv.dev/vulnerability/CVE-2026-3");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsCurrentVersionReport).IsTrue();
        await Assert.That(row.FromVersion).IsEqualTo("8.4.0");
    }

    [Test]
    public async Task WriteReportsAsync_AdvisoryNotice_SummaryStatesTheAdvisory()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var advisory = new SecurityAdvisory("CVE-2026-4", "HIGH", null, "RCE.", "8.4.1", "https://osv.dev/vulnerability/CVE-2026-4");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().Content.Report.Summary)
            .IsEqualTo("Security advisory affects the current version 8.4.0.");
    }
}
