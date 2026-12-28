using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// A rescan that records no new transition still moves the open update report when the registry's standing on
/// a version changed: its target was withdrawn, or a withdrawn version is offered again.
/// </summary>
public sealed class LocalReportWriterStandingChangeTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    [Arguments(RegistryStanding.Delisted, new[] { "8.5.0" })]
    [Arguments(RegistryStanding.Removed, new string[0])]
    public async Task WriteReportsAsync_TargetWithdrawnOnARescan_RetiresTheUpdate(RegistryStanding withdrawn, string[] seenAgain)
    {
        var (entry, writer) = await SeedAsync();
        await writer.WriteReportsAsync(Scan(entry.Id, ["8.5.0"]), CancellationToken.None);

        await writer.WriteReportsAsync(Rescan(entry.Id, seenAgain, ("8.5.0", withdrawn)), CancellationToken.None);

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    /// <summary>An update from an unresolved version is stored from <c>unknown</c>; a rescan still finds it.</summary>
    [Test]
    public async Task WriteReportsAsync_TargetWithdrawnFromAnUnresolvedVersion_RetiresTheUpdate()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", string.Empty, "src/App.csproj");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        await writer.WriteReportsAsync(Scan(entry.Id, ["8.5.0"]) with { LatestKnownVersion = string.Empty }, CancellationToken.None);

        await writer.WriteReportsAsync(
            Rescan(entry.Id, [], ("8.5.0", RegistryStanding.Removed)) with { LatestKnownVersion = string.Empty },
            CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Where(r => !r.IsCurrentVersionReport)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_TargetWithdrawnOnARescan_MovesTheUpdateToTheNewestOfferedStable()
    {
        var (entry, writer) = await SeedAsync();
        await writer.WriteReportsAsync(Scan(entry.Id, ["8.5.0", "8.6.0"]), CancellationToken.None);

        var result = await writer.WriteReportsAsync(
            Rescan(entry.Id, ["8.5.0", "8.6.0"], ("8.6.0", RegistryStanding.Delisted)), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.5.0");
        await Assert.That(row.ToMarkdown()).DoesNotContain("### 8.6.0");
        await Assert.That(result.Written).IsEqualTo(1);
    }

    /// <summary>A failed detector sees nothing and concludes nothing: no evidence the target is gone.</summary>
    [Test]
    public async Task WriteReportsAsync_RescanConcludesNothingOnTheTarget_LeavesTheUpdate()
    {
        var (entry, writer) = await SeedAsync();
        await writer.WriteReportsAsync(Scan(entry.Id, ["8.5.0"]), CancellationToken.None);

        await writer.WriteReportsAsync(Rescan(entry.Id, []), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().ToVersion).IsEqualTo("8.5.0");
    }

    /// <summary>The target is still offered, so a scan that did not list it is no reason to retire it.</summary>
    [Test]
    public async Task WriteReportsAsync_TargetOfferedButNotListed_LeavesTheUpdate()
    {
        var (entry, writer) = await SeedAsync();
        await writer.WriteReportsAsync(Scan(entry.Id, ["8.5.0"]), CancellationToken.None);

        await writer.WriteReportsAsync(Rescan(entry.Id, [], ("8.5.0", RegistryStanding.Offered)), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().ToVersion).IsEqualTo("8.5.0");
    }

    /// <summary>A source that failed to list 8.6.0 is no evidence it was withdrawn.</summary>
    [Test]
    public async Task WriteReportsAsync_LowerVersionOfferedAndTargetNotListed_LeavesTheUpdate()
    {
        var (entry, writer) = await SeedAsync();
        await writer.WriteReportsAsync(Scan(entry.Id, ["8.5.0", "8.6.0"]), CancellationToken.None);

        await writer.WriteReportsAsync(Rescan(entry.Id, ["8.5.0"], ("8.5.0", RegistryStanding.Offered)), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().ToVersion).IsEqualTo("8.6.0");
    }

    /// <summary>Without an open update, only a standing concluded on the target writes one.</summary>
    [Test]
    public async Task WriteReportsAsync_NoOpenUpdateAndNoStandingOnTheTarget_WritesNoUpdate()
    {
        var (entry, writer) = await SeedAsync();

        await writer.WriteReportsAsync(Rescan(entry.Id, ["8.5.0"]), CancellationToken.None);

        await Assert.That(await _fixture.RowsAsync(entry.Id)).IsEmpty();
    }

    [Test]
    public async Task WriteReportsAsync_RescanWithTheTargetStillOffered_LeavesTheUpdateUnwritten()
    {
        var (entry, writer) = await SeedAsync();
        await writer.WriteReportsAsync(Scan(entry.Id, ["8.5.0"]), CancellationToken.None);
        var before = (await _fixture.RowsAsync(entry.Id)).Single();

        var result = await writer.WriteReportsAsync(
            Rescan(entry.Id, ["8.5.0"], ("8.5.0", RegistryStanding.Offered)), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().GeneratedAt).IsEqualTo(before.GeneratedAt);
        await Assert.That(result.Written).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_WithdrawnVersionOfferedAgain_WritesTheUpdate()
    {
        var (entry, writer) = await SeedAsync();
        await writer.WriteReportsAsync(
            Scan(entry.Id, ["8.5.0"]) with { Standing = Standing("8.5.0", RegistryStanding.Delisted) }, CancellationToken.None);

        var result = await writer.WriteReportsAsync(
            Rescan(entry.Id, ["8.5.0"], ("8.5.0", RegistryStanding.Offered)), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().ToVersion).IsEqualTo("8.5.0");
        await Assert.That(result.Written).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_NewerVersionOfferedAgain_MovesTheUpdateUpAndKeepsTheNotesBelow()
    {
        var (entry, writer) = await SeedAsync();
        await writer.WriteReportsAsync(
            Scan(entry.Id, ["8.5.0", "8.6.0"]) with { Standing = Standing("8.6.0", RegistryStanding.Delisted) },
            CancellationToken.None);

        await writer.WriteReportsAsync(
            Rescan(entry.Id, ["8.5.0", "8.6.0"], ("8.6.0", RegistryStanding.Offered)), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.6.0");
        await Assert.That(row.ToMarkdown()).Contains("### 8.5.0");
    }

    [Test]
    public async Task WriteReportsAsync_OfferedAgainOnAFrozenIntegration_WritesTheUpdateSuppressed()
    {
        var (entry, writer) = await SeedAsync(isFrozen: true);

        await writer.WriteReportsAsync(
            Rescan(entry.Id, ["8.5.0"], ("8.5.0", RegistryStanding.Offered)), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That((row.ToVersion, row.IsSuppressed)).IsEqualTo(("8.5.0", true));
    }

    [Test]
    public async Task WriteReportsAsync_RescansOfAFrozenVulnerableIntegration_KeepTheUpdateBesideTheNotice()
    {
        var (entry, _) = await SeedAsync(isFrozen: true);
        var advisory = new SecurityAdvisory("GHSA-new", "HIGH", null, "fresh", "8.4.1", "");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));
        await writer.WriteReportsAsync(Scan(entry.Id, ["8.5.0"]), CancellationToken.None);

        for (var rescan = 0; rescan < 2; rescan++)
        {
            await writer.WriteReportsAsync(
                Rescan(entry.Id, ["8.5.0"], ("8.5.0", RegistryStanding.Offered)), CancellationToken.None);

            var rows = await _fixture.RowsAsync(entry.Id);
            await Assert.That(rows.Select(r => (r.ToVersion, r.IsSuppressed)))
                .IsEquivalentTo([("8.4.0", false), ("8.5.0", false)]);
        }
    }

    /// <summary>The first case writes back a lost update; the second moves a revealed one to a newer version.</summary>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriteReportsAsync_UncheckedUpdateBesideANoticeStatingAnAdvisory_IsNotSuppressed(bool newVersion)
    {
        var (entry, _) = await SeedAsync(isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.4.0", advisory: true);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));
        var context = newVersion
            ? Scan(entry.Id, ["8.5.0"])
            : Rescan(entry.Id, ["8.5.0"], ("8.5.0", RegistryStanding.Offered));

        var result = await writer.WriteReportsAsync(context, CancellationToken.None);

        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows.Select(r => (r.ToVersion, r.IsSuppressed)))
            .IsEquivalentTo([("8.4.0", false), ("8.5.0", false)]);
        await Assert.That((result.Suppressed, result.Overrides, result.Vulnerable)).IsEqualTo((0, 1, 1));
    }

    [Test]
    public async Task WriteReportsAsync_UncheckedUpdateCarryingTheNoticesAdvisory_CountsAsOneOverride()
    {
        var (entry, _) = await SeedAsync(isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.4.0", advisory: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", advisory: true);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));

        var result = await writer.WriteReportsAsync(Scan(entry.Id, ["8.6.0"]), CancellationToken.None);

        await Assert.That((result.Suppressed, result.Overrides, result.Vulnerable)).IsEqualTo((0, 1, 1));
    }

    /// <summary>A floating project can take the update, so a pinned one beside it does not hold it back.</summary>
    [Test]
    public async Task WriteReportsAsync_OfferedAgainOnAPartlyFrozenIntegration_WritesTheUpdate()
    {
        var (entry, writer) = await SeedAsync(isFrozen: true);
        await _fixture.LocalStore.ReplaceOccurrencesAsync(
            entry.Id,
            [
                new OccurrenceRecord { IntegrationId = entry.Id, ManifestPath = "src/App.csproj", ResolvedVersion = "8.4.0", IsFrozen = true },
                new OccurrenceRecord { IntegrationId = entry.Id, ManifestPath = "src/Lib.csproj", ResolvedVersion = "8.4.0", IsFrozen = false },
            ],
            CancellationToken.None);

        await writer.WriteReportsAsync(
            Rescan(entry.Id, ["8.5.0"], ("8.5.0", RegistryStanding.Offered)), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().ToVersion).IsEqualTo("8.5.0");
    }

    private async Task<(InventoryEntry Entry, LocalReportWriter Writer)> SeedAsync(bool isFrozen = false)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen);
        return (entry, _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean));
    }

    /// <summary>A scan from 8.4.0 that recorded a new transition to each of <paramref name="versions"/>.</summary>
    private static ReportWriteContext Scan(Guid integrationId, string[] versions) =>
        NewVersions(integrationId, "8.4.0", versions);

    /// <summary>A rescan from 8.4.0 that saw <paramref name="seenAgain"/> again and recorded nothing new.</summary>
    private static ReportWriteContext Rescan(
        Guid integrationId, string[] seenAgain, params (string Version, RegistryStanding Standing)[] concluded) =>
        ReportContexts.WithoutTransitions(integrationId, "8.4.0") with
        {
            RecordedDeltas = Scan(integrationId, seenAgain).VersionDeltas,
            Standing = concluded.ToDictionary(c => c.Version, c => c.Standing),
        };
}
