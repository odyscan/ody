using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Orchestration.Scanning;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>A repeat scan of a version with an advisory that an open update report already states.</summary>
public sealed class LocalReportWriterRepeatScanTests : IDisposable
{
    private static readonly SecurityAdvisory Advisory = new("CVE-1", "HIGH", null, "RCE.", "8.4.1", "u");

    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    [Arguments(false, true)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(true, false)]
    public async Task WriteReportsAsync_NothingChanged_KeepsTheOneReportAndCountsItsAdvisory(bool isFrozen, bool checkRuns)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen);
        await WriteAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), Found);
        var first = await _fixture.RowsAsync(entry.Id);

        var result = await WriteAsync(
            ReportContexts.WithoutTransitions(entry.Id, "8.4.0"), checkRuns ? Found : AdvisoryLookup.Unavailable);

        var second = await _fixture.RowsAsync(entry.Id);
        await Assert.That(second.Select(r => (r.ToVersion, r.IsSuppressed, r.GeneratedAt)))
            .IsEquivalentTo(first.Select(r => (r.ToVersion, r.IsSuppressed, r.GeneratedAt)));
        await Assert.That(second).Count().IsEqualTo(1);
        await Assert.That((result.Written, result.Updated, result.Vulnerable, result.Overrides))
            .IsEqualTo((0, 0, 1, isFrozen ? 1 : 0));
    }

    [Test]
    public async Task WriteReportsAsync_VersionAlsoRemoved_NoticeStatesOnlyTheRemoval()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json", isFrozen: true);
        await WriteAsync(SingleDeltaContext(entry.Id, "1.3.0", "1.4.0"), Found);

        var result = await WriteAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.3.0", RegistryStanding.Removed) },
            Found);

        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows.Single(r => !r.IsCurrentVersionReport).CarriesAdvisory).IsTrue();
        var notice = rows.Single(r => r.IsCurrentVersionReport);
        await Assert.That((notice.CarriesAdvisory, notice.CarriesStanding, notice.IsSuppressed)).IsEqualTo((false, true, false));
        await Assert.That((result.Written, result.Vulnerable, result.Overrides)).IsEqualTo((1, 1, 1))
            .Because("one frozen package is one lifted freeze, whatever its reports state");
    }

    [Test]
    public async Task WriteReportsAsync_NoticeFromBeforeTheUpdate_IsFoldedIntoTheUpdateOnceACheckRuns()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        var rescan = ReportContexts.WithoutTransitions(entry.Id, "8.4.0");
        await WriteAsync(rescan, Found);
        await WriteAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), AdvisoryLookup.Unavailable);

        await WriteAsync(rescan, AdvisoryLookup.Unavailable);
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single(r => r.IsCurrentVersionReport).CarriesAdvisory).IsTrue()
            .Because("the update does not state the advisory yet, so only the notice does");

        var folded = await WriteAsync(rescan, Found);
        await Assert.That(folded.Updated).IsEqualTo(0).Because("the notice stated the advisory already");
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That((row.ToVersion, row.CarriesAdvisory)).IsEqualTo(("8.5.0", true));
    }

    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task WriteReportsAsync_LastTargetWithdrawnWhileTheCheckCannotRun_MovesTheAdvisoryToANotice(
        bool isFrozen, bool isDeprecated)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json", isFrozen);
        await _fixture.StoreNpmVersionAsync(entry.Id, "1.3.0", isDeprecated ? "use padStart" : null);
        await WriteAsync(SingleDeltaContext(entry.Id, "1.3.0", "1.4.0"), Found);
        var withdrawn = ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with
        {
            Standing = Standing("1.4.0", RegistryStanding.Removed),
        };

        var result = await WriteAsync(withdrawn, AdvisoryLookup.Unavailable);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That((row.IsCurrentVersionReport, row.CarriesAdvisory, row.CarriesDeprecation, row.IsSuppressed))
            .IsEqualTo((true, true, isDeprecated, false));
        await Assert.That((result.Vulnerable, result.Overrides)).IsEqualTo((1, isFrozen ? 1 : 0));
    }

    [Test]
    public async Task WriteReportsAsync_LastTargetWithdrawnAndTheCheckIsClean_LeavesNoReport()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        await WriteAsync(SingleDeltaContext(entry.Id, "1.3.0", "1.4.0"), Found);

        await WriteAsync(
            ReportContexts.WithoutTransitions(entry.Id, "1.3.0") with { Standing = Standing("1.4.0", RegistryStanding.Removed) },
            AdvisoryLookup.Found([]));

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WriteReportsAsync_FrozenVulnerableVersionIsDeprecated_ShowsTheNoticeUntilTheDeprecationIsLifted(bool checkRuns)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json", isFrozen: true);
        await _fixture.StoreNpmVersionAsync(entry.Id, "1.3.0", "use padStart");
        var rescan = ReportContexts.WithoutTransitions(entry.Id, "1.3.0");
        var lookup = checkRuns ? Found : AdvisoryLookup.Unavailable;

        var first = await WriteAsync(SingleDeltaContext(entry.Id, "1.3.0", "1.4.0"), Found);
        await AssertNoticeIsShownAsync(entry.Id, first);

        var second = await WriteAsync(rescan, lookup);
        await AssertNoticeIsShownAsync(entry.Id, second);

        await _fixture.StoreNpmVersionAsync(entry.Id, "1.3.0", null);
        await WriteAsync(rescan, lookup);
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().ToVersion).IsEqualTo("1.4.0");
    }

    [Test]
    public async Task WriteReportsAsync_DeprecationLiftedOnAHiddenUncheckedNotice_RemovesIt()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json", isFrozen: true);
        await _fixture.StoreNpmVersionAsync(entry.Id, "1.3.0", "use padStart");
        var rescan = ReportContexts.WithoutTransitions(entry.Id, "1.3.0");
        await WriteAsync(rescan, AdvisoryLookup.Unavailable);

        await _fixture.StoreNpmVersionAsync(entry.Id, "1.3.0", null);
        await WriteAsync(rescan, AdvisoryLookup.Found([]));

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    private async Task AssertNoticeIsShownAsync(Guid integrationId, ReportWriteResult result)
    {
        var notice = (await _fixture.RowsAsync(integrationId)).Single(r => r.IsCurrentVersionReport);
        await Assert.That((notice.CarriesDeprecation, notice.IsSuppressed, notice.FreezeNote)).IsEqualTo((true, false, string.Empty));
        await Assert.That((result.Suppressed, result.Overrides, result.Vulnerable)).IsEqualTo((0, 1, 1));
    }

    private static AdvisoryLookup Found => AdvisoryLookup.Found([Advisory]);

    private Task<ReportWriteResult> WriteAsync(ReportWriteContext context, AdvisoryLookup lookup) =>
        _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(lookup)).WriteReportsAsync(context, CancellationToken.None);
}
