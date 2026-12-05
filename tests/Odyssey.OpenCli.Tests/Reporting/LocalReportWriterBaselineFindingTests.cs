using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// <see cref="LocalReportWriterTests"/> for a finding on the version an update moves off, which takes its own
/// row beside the update.
/// </summary>
public sealed class LocalReportWriterBaselineFindingTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_DeprecatedBaseline_WritesTheCurrentVersionRowBesideTheUpdateRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "request", "2.88.1", "package.json");
        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.1", deprecated: "upgrade");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        var context = SingleDeltaContext(entry.Id, "2.88.1", "2.88.2");

        var result = await writer.WriteReportsAsync(context, CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(2);
        var currentVersionRow = (await _fixture.RowsAsync(entry.Id)).Single(r => r.IsCurrentVersionReport);
        await Assert.That(currentVersionRow.Severity).IsEqualTo("Medium");

        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.1", deprecated: null);
        await writer.WriteReportsAsync(context, CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("2.88.2")
            .Because("the deprecation was lifted before the next scan, so its row goes and the update stays");
    }

    [Test]
    public async Task WriteReportsAsync_RemovedBaseline_WritesTheCurrentVersionRowBesideTheUpdateRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var npmUnpublish = SingleDeltaContext(entry.Id, "1.3.0", "1.4.0") with
        {
            Standing = Standing("1.3.0", RegistryStanding.Removed),
        };

        var result = await writer.WriteReportsAsync(npmUnpublish, CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(2);

        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows).Count().IsEqualTo(2)
            .Because("the pulled version in use takes its own row beside the update");

        var update = rows.Single(r => r.ToVersion == "1.4.0");
        await Assert.That(update.Content.Standing).IsNull();

        var currentVersionRow = rows.Single(r => r.IsCurrentVersionReport);
        await Assert.That(currentVersionRow.FromVersion).IsEqualTo("1.3.0");
        await Assert.That(currentVersionRow.Severity).IsEqualTo("Critical");
        await Assert.That(currentVersionRow.Content.Standing).IsEqualTo(RegistryStanding.Removed);
    }

    [Test]
    public async Task WriteReportsAsync_ARescanWithTheVersionStillRemoved_KeepsBothRowsAndCountsNothingNew()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        var context = SingleDeltaContext(entry.Id, "1.3.0", "1.4.0") with
        {
            Standing = Standing("1.3.0", RegistryStanding.Removed),
        };

        await writer.WriteReportsAsync(context, CancellationToken.None);
        var second = await writer.WriteReportsAsync(context, CancellationToken.None);

        await Assert.That(second.Written).IsEqualTo(0);
        await Assert.That(await _fixture.RowsAsync(entry.Id)).Count().IsEqualTo(2)
            .Because("neither row supersedes the other: the update grades a version change, the other the version "
                + "itself");
    }

    [Test]
    public async Task WriteReportsAsync_StandingBackToOfferedBesideANewDelta_RetiresTheStandingRow()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);
        var context = SingleDeltaContext(entry.Id, "1.3.0", "1.4.0");

        await writer.WriteReportsAsync(
            context with { Standing = Standing("1.3.0", RegistryStanding.Removed) }, CancellationToken.None);
        await writer.WriteReportsAsync(
            context with { Standing = Standing("1.3.0", RegistryStanding.Offered) }, CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsCurrentVersionReport).IsFalse();
        await Assert.That(row.ToVersion).IsEqualTo("1.4.0");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenIntegrationWithBothAnAdvisoryAndARemoval_SplitsThemAcrossTheTwoRows()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "left-pad", "1.3.0", "package.json", isFrozen: true);
        var advisory = new SecurityAdvisory(
            "CVE-2026-2222", "HIGH", null, "Prototype pollution.", "1.4.0", "https://osv.dev/vulnerability/CVE-2026-2222");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));
        var context = SingleDeltaContext(entry.Id, "1.3.0", "1.4.0") with
        {
            Standing = Standing("1.3.0", RegistryStanding.Removed),
        };

        var result = await writer.WriteReportsAsync(context, CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(2);
        await Assert.That(result.Overrides).IsEqualTo(2)
            .Because("the advisory pierces the freeze, and the removal is an override in its own right");

        var rows = await _fixture.RowsAsync(entry.Id);
        var update = rows.Single(r => !r.IsCurrentVersionReport);
        await Assert.That(update.CarriesAdvisory).IsTrue();
        await Assert.That(update.IsSuppressed).IsFalse();
        await Assert.That(update.Content.Standing).IsNull()
            .Because("the update grades a version change and states nothing about the registry");

        var currentVersionRow = rows.Single(r => r.IsCurrentVersionReport);
        await Assert.That(currentVersionRow.Content.Standing).IsEqualTo(RegistryStanding.Removed);
        await Assert.That(currentVersionRow.Severity).IsEqualTo("Critical");
        await Assert.That(currentVersionRow.IsSuppressed).IsFalse()
            .Because("a removal pierces the freeze, so the standing row is not held back either");
        await Assert.That(currentVersionRow.CarriesAdvisory).IsFalse();
    }

    [Test]
    public async Task WriteReportsAsync_DeprecatedBaselineOnAFrozenIntegration_CountsBothRowsAsSuppressed()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("npm", "request", "2.88.2", "package.json", isFrozen: true);
        await _fixture.StoreNpmVersionAsync(entry.Id, "2.88.2", deprecated: "request has been deprecated");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "2.88.2", "3.0.0"), CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(2);
        await Assert.That(result.Written).IsEqualTo(0);
        var rows = await _fixture.RowsAsync(entry.Id);
        await Assert.That(rows.Count).IsEqualTo(2);
        await Assert.That(rows.All(r => r.IsSuppressed)).IsTrue();
    }
}
