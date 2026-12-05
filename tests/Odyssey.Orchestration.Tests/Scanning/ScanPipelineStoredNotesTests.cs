using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;
using static Odyssey.Orchestration.Tests.Scanning.ScanPipelineSetup;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>Which enrichment a new version row stores as its release notes.</summary>
public sealed class ScanPipelineStoredNotesTests
{
    private static VersionDelta DeltaWith(string version, params VersionEnrichment[] enrichments) =>
        new(version, DateTime.UtcNow, enrichments, null);

    private static VersionEnrichment Enrichment(string text, EnrichmentKind kind) =>
        new(SourceType: ScanSourceType.Custom, Text: text, Kind: kind);

    private static async Task<InMemoryScanStore> ScanWithAsync(params VersionEnrichment[] enrichments)
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var scanner = FakeIntegrationScanner.Returning(DeltaWith("2.0.0", enrichments));

        await CreatePipeline(store, scanner).ExecuteScanAsync(store.Target!.Id);

        return store;
    }

    [Test]
    public async Task ExecuteScan_WithSeveralEnrichments_StoresTheBestKindNotTheFirst()
    {
        var store = await ScanWithAsync(
            Enrichment("Please read the upgrade guide.", EnrichmentKind.RegistryMetadata),
            Enrichment("Fixed ThrowOnFailures not being passed through.", EnrichmentKind.ChangelogSection));

        await Assert.That(store.Versions).Count().IsEqualTo(1);
        await Assert.That(store.Versions[0].ReleaseNotes)
            .IsEqualTo("Fixed ThrowOnFailures not being passed through.")
            .Because("a package whose build stamps one blurb into every version must not store that over the changelog");
    }

    [Test]
    public async Task ExecuteScan_WithAPublishedRelease_PrefersItOverEveryOtherKind()
    {
        var store = await ScanWithAsync(
            Enrichment("registry", EnrichmentKind.RegistryMetadata),
            Enrichment("published", EnrichmentKind.PublishedRelease),
            Enrichment("changelog", EnrichmentKind.ChangelogSection));

        await Assert.That(store.Versions[0].ReleaseNotes).IsEqualTo("published");
    }

    [Test]
    public async Task ExecuteScan_WithTwoEnrichmentsOfOneKind_StoresTheFirst()
    {
        var store = await ScanWithAsync(
            Enrichment("first", EnrichmentKind.ChangelogSection),
            Enrichment("second", EnrichmentKind.ChangelogSection));

        await Assert.That(store.Versions[0].ReleaseNotes).IsEqualTo("first")
            .Because("nothing ranks two changelog sources against each other, and source order is stable");
    }

    [Test]
    public async Task ExecuteScan_WithUnlabelledEnrichments_StoresTheFirst()
    {
        var store = await ScanWithAsync(
            Enrichment("first", EnrichmentKind.Unspecified),
            Enrichment("second", EnrichmentKind.Unspecified));

        await Assert.That(store.Versions[0].ReleaseNotes).IsEqualTo("first")
            .Because("a third-party enricher may never say what it read");
    }

    [Test]
    public async Task ExecuteScan_WithAnUnlabelledEnrichmentAndANamedOne_StoresTheNamedOne()
    {
        var store = await ScanWithAsync(
            Enrichment("unlabelled", EnrichmentKind.Unspecified),
            Enrichment("registry", EnrichmentKind.RegistryMetadata));

        await Assert.That(store.Versions[0].ReleaseNotes).IsEqualTo("registry");
    }

    [Test]
    public async Task ExecuteScan_WhenTheBestKindHasNoText_StoresTheBestKindThatDoes()
    {
        var store = await ScanWithAsync(
            Enrichment("Fixed the retry backoff.", EnrichmentKind.ChangelogSection),
            Enrichment("   " + Environment.NewLine + "  ", EnrichmentKind.PublishedRelease));

        await Assert.That(store.Versions[0].ReleaseNotes).IsEqualTo("Fixed the retry backoff.")
            .Because("a whitespace-only release body is a hit to its enricher and would outrank every other kind");
    }

    [Test]
    public async Task ExecuteScan_WhenEveryEnrichmentIsBlank_StoresEmptyReleaseNotes()
    {
        var store = await ScanWithAsync(
            Enrichment(string.Empty, EnrichmentKind.RegistryMetadata),
            Enrichment("  ", EnrichmentKind.PublishedRelease));

        await Assert.That(store.Versions[0].ReleaseNotes).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ExecuteScan_WithNoEnrichments_StoresEmptyReleaseNotes()
    {
        var store = await ScanWithAsync();

        await Assert.That(store.Versions[0].ReleaseNotes).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ExecuteScan_WhenOneEnrichmentIsStored_StillReportsOnAllOfThem()
    {
        var store = new InMemoryScanStore { Target = Target([Source()]) };
        var scanner = FakeIntegrationScanner.Returning(DeltaWith(
            "2.0.0",
            Enrichment("registry", EnrichmentKind.RegistryMetadata),
            Enrichment("published", EnrichmentKind.PublishedRelease)));
        var reportWriter = new RecordingReportWriter();

        await CreatePipeline(store, scanner, reportWriter).ExecuteScanAsync(store.Target!.Id);

        await Assert.That(reportWriter.LastContext).IsNotNull();
        await Assert.That(reportWriter.LastContext!.VersionDeltas[0].Enrichments).Count().IsEqualTo(2)
            .Because("the choice limits what is stored, not what is reported: the others may carry breaking changes");
        await Assert.That(store.Versions[0].ReleaseNotes).IsEqualTo("published");
    }
}
