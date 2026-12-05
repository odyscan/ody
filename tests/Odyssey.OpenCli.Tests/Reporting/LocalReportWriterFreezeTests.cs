using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Reporting;
using static Odyssey.OpenCli.Tests.Reporting.LocalReportWriterSetup;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>
/// <see cref="LocalReportWriterTests"/> for an update on a frozen integration: suppressed, or overridden by an
/// advisory.
/// </summary>
public sealed class LocalReportWriterFreezeTests : IDisposable
{
    private readonly LocalReportWriterFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Test]
    public async Task WriteReportsAsync_FrozenWithoutAdvisory_SuppressesWithNote()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(0);
        await Assert.That(result.Suppressed).IsEqualTo(1);
        await Assert.That(result.NotChecked).IsEqualTo(0);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsSuppressed).IsTrue();
        await Assert.That(row.FreezeNote).Contains("no security advisory");
        await Assert.That(row.ToMarkdown()).Contains("**Frozen:**");
    }

    /// <summary>8.4.0→8.5.0 surfaced while the integration floated; then it was frozen and 8.6.0 shipped.</summary>
    [Test]
    public async Task WriteReportsAsync_SuppressedWrite_RetiresThePlainUpdateSurfacedBeforeTheFreeze()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0");
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var result = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.6.0"), CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(1);
        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.ToVersion).IsEqualTo("8.6.0");
        await Assert.That(row.IsSuppressed).IsTrue();
    }

    [Test]
    public async Task WriteReportsAsync_UncheckedWriteOverTheSurfacedRowThatCarriesAnAdvisory_CarriesItPastTheFreeze()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", advisory: true);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.6.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That((row.ToVersion, row.IsSuppressed)).IsEqualTo(("8.6.0", false));
        await Assert.That(row.CarriesAdvisory).IsTrue()
            .Because("an unchecked write is no evidence the advisory was withdrawn, so the replacement carries it");
    }

    [Test]
    public async Task WriteReportsAsync_CleanSuppressedWriteOverTheSurfacedRowThatCarriesAnAdvisory_RetiresIt()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        await _fixture.SeedRowAsync(entry, "8.4.0", "8.5.0", advisory: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.6.0"), CancellationToken.None);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That((row.ToVersion, row.IsSuppressed)).IsEqualTo(("8.6.0", true))
            .Because("a clean check is evidence the advisory was withdrawn, so a suppressed write retires the row "
                + "that stated it");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenWithAdvisory_OverridesWithAdvisorySection()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var advisory = new SecurityAdvisory("GHSA-aaaa-bbbb-cccc", "HIGH", null, "RCE in pipeline.", "8.4.1", "https://osv.dev/vulnerability/GHSA-aaaa-bbbb-cccc");
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Found([advisory])));

        var result = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.Written).IsEqualTo(1);
        await Assert.That(result.Overrides).IsEqualTo(1);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsSuppressed).IsFalse();
        var markdown = row.ToMarkdown();
        await Assert.That(markdown).Contains("Security advisory");
        await Assert.That(markdown).Contains("GHSA-aaaa-bbbb-cccc");
        await Assert.That(markdown).Contains("Fixed in: 8.4.1");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenAdvisoryUnavailable_SuppressesAndFlagsNotChecked()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(new FakeSecurityAdvisoryProvider(AdvisoryLookup.Unavailable));

        var result = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(1);
        await Assert.That(result.NotChecked).IsEqualTo(1);

        var row = (await _fixture.RowsAsync(entry.Id)).Single();
        await Assert.That(row.IsSuppressed).IsTrue();
        await Assert.That(row.ToMarkdown()).Contains("not vuln-checked");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenChecksTheLatestKnownVersion()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Clean);
        var writer = _fixture.CreateWriter(provider);

        await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(provider.LastQuery).IsNotNull();
        await Assert.That(provider.LastQuery!.Value.Version).IsEqualTo("8.4.0");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenPrivateFeed_SuppressesNotCheckedWithoutQuerying()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync(
            "nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true,
            resolvedFeedUrl: "https://artifactory.corp.local/api/nuget/v3/index.json");
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Clean);
        var writer = _fixture.CreateWriter(provider);

        var result = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(1);
        await Assert.That(result.NotChecked).IsEqualTo(1);
        await Assert.That(provider.LastQuery).IsNull()
            .Because("a private feed's package name must never reach OSV");
    }

    [Test]
    public async Task WriteReportsAsync_FrozenOfflineCheckDisabled_SuppressesNotCheckedWithoutQuerying()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Clean);
        var writer = _fixture.CreateWriter(provider);

        var noEnrichment = SingleDeltaContext(entry.Id, "8.4.0", "8.5.0") with { CheckAdvisories = false };
        var result = await writer.WriteReportsAsync(noEnrichment, CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(1);
        await Assert.That(result.NotChecked).IsEqualTo(1);
        await Assert.That(provider.LastQuery).IsNull();
    }

    [Test]
    public async Task WriteReportsAsync_FrozenBlankLatestKnownVersion_SuppressesNotCheckedInsteadOfClean()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var provider = new FakeSecurityAdvisoryProvider(AdvisoryLookup.Clean);
        var writer = _fixture.CreateWriter(provider);

        var context = SingleDeltaContext(entry.Id, string.Empty, "8.5.0");
        var result = await writer.WriteReportsAsync(context, CancellationToken.None);

        await Assert.That(result.Suppressed).IsEqualTo(1);
        await Assert.That(result.NotChecked).IsEqualTo(1);
        await Assert.That(provider.LastQuery).IsNull();
    }

    [Test]
    public async Task WriteReportsAsync_FrozenSuppressCalledTwice_StillReportsSuppressedOnDedup()
    {
        await _fixture.LocalStore.InitializeAsync(CancellationToken.None);
        var entry = await _fixture.SeedAsync("nuget", "Polly", "8.4.0", "src/App.csproj", isFrozen: true);
        var writer = _fixture.CreateWriter(FakeSecurityAdvisoryProvider.Clean);

        var first = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);
        var second = await writer.WriteReportsAsync(SingleDeltaContext(entry.Id, "8.4.0", "8.5.0"), CancellationToken.None);

        await Assert.That(first.Suppressed).IsEqualTo(1);
        await Assert.That(second.Suppressed).IsEqualTo(1)
            .Because("the second write has the same key, but the suppression is reported every run");
        await Assert.That(second.Written).IsEqualTo(0);
    }
}
