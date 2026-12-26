using System.Diagnostics;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Reporting.Models;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// <see cref="LocalReportWriterWithoutTransitionsTests"/> for the freeze an earlier update row was written with,
/// re-graded and re-stamped.
/// </summary>
public sealed class LocalReportWriterRegradeTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_FrozenCleanWithStandingSuppressedReport_ReaffirmsSuppressed()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var first = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);
        await Assert.That(first.Suppressed).IsEqualTo(1);

        var rescanOfAKnownTransition = ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0");
        var second = await writer.WriteReportsAsync(rescanOfAKnownTransition, CancellationToken.None);

        await Assert.That(second.Suppressed).IsEqualTo(1);
        await Assert.That(second.NotChecked).IsEqualTo(0);
        await Assert.That(second.Written).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_FreezeLiftedOverASuppressedUpdate_RevealsIt()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", suppressed: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That((row.ToVersion, row.IsSuppressed, row.FreezeNote)).IsEqualTo(("8.5.0", false, string.Empty));
        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.Suppressed).IsEqualTo(0);
    }

    [Test]
    public async Task WriteReportsAsync_FreezeAddedOverAVisibleUpdate_SuppressesIt()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That((row.ToVersion, row.IsSuppressed)).IsEqualTo(("8.5.0", true));
        await Assert.That(row.FreezeNote).Contains("no security advisory");
        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.Suppressed).IsEqualTo(1);
    }

    [Test]
    public async Task WriteReportsAsync_FreezeAddedOverAVisibleUpdate_TracesTheRegrade()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        object? freezeRegraded = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == OpenCliTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.GetTagItem("integration.id") as string == entry.Id.ToString())
                    freezeRegraded = activity.GetTagItem("report.freeze_regraded");
            },
        };
        ActivitySource.AddActivityListener(listener);

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(freezeRegraded).IsEqualTo(1);
    }

    /// <summary>
    /// An update row keeps its advisories until a scan finds a newer version, so the freeze they pierce does not
    /// move with the lookup.
    /// </summary>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WriteReportsAsync_FrozenUpdateStatingAnAdvisory_StaysRevealed(bool lookupAvailable)
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", advisory: true);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(
            lookupAvailable ? AdvisoryLookup.Clean : AdvisoryLookup.Unavailable));

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single(r => !r.IsCurrentVersionReport);
        await Assert.That((row.IsSuppressed, row.CarriesAdvisory)).IsEqualTo((false, true));
    }

    [Test]
    public async Task WriteReportsAsync_AdvisoryFoundOverASuppressedUpdate_RevealsItBesideTheNotice()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", suppressed: true);

        await RescanAsync(entry.Id, AdvisoryLookup.Found([Advisory]));

        await Assert.That(await PlacedRowsAsync(entry.Id)).IsEquivalentTo([("8.4.0", false), ("8.5.0", false)]);
    }

    /// <summary>An unavailable lookup is no evidence the advisory is gone; a clean one is.</summary>
    [Test]
    public async Task WriteReportsAsync_AdvisoryWithdrawnOverARevealedUpdate_SuppressesItAgain()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", suppressed: true);
        await RescanAsync(entry.Id, AdvisoryLookup.Found([Advisory]));

        await RescanAsync(entry.Id, AdvisoryLookup.Unavailable);
        await Assert.That(await PlacedRowsAsync(entry.Id)).IsEquivalentTo([("8.4.0", false), ("8.5.0", false)]);

        await RescanAsync(entry.Id, AdvisoryLookup.Clean);
        await Assert.That(await PlacedRowsAsync(entry.Id)).IsEquivalentTo([("8.5.0", true)]);
    }

    [Test]
    public async Task WriteReportsAsync_FreezeLiftedOverAnUpdateFromAnotherVersion_LeavesItAsItStands()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: false);
        await _fixture.SeedRowAsync(entry, "8.3.0", "8.5.0", suppressed: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().IsSuppressed).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_CleanCheckAfterUnavailable_RestampsStaleFreezeNote()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);

        var offlineWriter = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));
        await offlineWriter.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);
        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().FreezeNote).Contains("not vuln-checked");

        var onlineWriter = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        var result = await onlineWriter.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(1);
        await Assert.That(result.NotChecked).IsEqualTo(0);
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.FreezeNote).DoesNotContain("not vuln-checked");
        await Assert.That(row.FreezeNote).Contains("no security advisory");
        await Assert.That(row.IsSuppressed).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_FloatingCleanCheck_LeavesTheFreezeNoteOnAnotherVersionsSuppressedRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj");
        const string notChecked = "advisory check unavailable — not vuln-checked; held out of routine update reports";
        var stale = ChangeReportRecord.OnCurrentVersion(
            entry.Id, entry.Ecosystem, entry.Identifier, "8.3.0", new("stale", Severity.Low, [], [])) with
        {
            ToVersion = "8.5.0",
            IsSuppressed = true,
            FreezeNote = notChecked,
        };
        await _fixture.Reports.UpsertAsync(stale, [], CancellationToken.None);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(ReportWriteContext.WithoutTransitions(entry.Id, "8.4.0"), CancellationToken.None);

        await Assert.That((await _fixture.RowsAsync(entry.Id)).Single().FreezeNote).IsEqualTo(notChecked);
    }

    private static SecurityAdvisory Advisory => new("GHSA-new", "HIGH", null, "fresh", "", "");

    private async Task RescanAsync(Guid integrationId, AdvisoryLookup lookup) =>
        await _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(lookup))
            .WriteReportsAsync(ReportWriteContext.WithoutTransitions(integrationId, "8.4.0"), CancellationToken.None);

    private async Task<List<(string ToVersion, bool IsSuppressed)>> PlacedRowsAsync(Guid integrationId) =>
        [.. (await _fixture.RowsAsync(integrationId)).Select(r => (r.ToVersion, r.IsSuppressed))];
}
