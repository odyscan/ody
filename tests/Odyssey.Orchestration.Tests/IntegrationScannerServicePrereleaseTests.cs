using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>A prerelease's notes are looked up only when a project tracks prereleases; it is recorded either way.</summary>
public sealed class IntegrationScannerServicePrereleaseTests
{
    private static readonly DateTime Released = new(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc);

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IIntegrationScanner _scanner;

    public IntegrationScannerServicePrereleaseTests()
    {
        _scanner = _registrations.CreateScanner();
    }

    [Test]
    public async Task ScanAsync_PrereleaseNobodyTracks_RecordsItWithoutLookingItUp()
    {
        var enricher = EnricherWithNotes();
        var request = ScanWith(enricher, "1.2.0-beta.1", "1.2.0");

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString))
            .IsEquivalentTo(["1.2.0-beta.1", "1.2.0"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        var beta = result.Versions[0];
        await Assert.That(beta.Enrichments).IsEmpty();
        await Assert.That(beta.NoNotesReason).IsEmpty();
        _ = enricher.DidNotReceive().EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.2.0-beta.1", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
        _ = enricher.Received(1).EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_PrereleaseAProjectTracks_LooksItUp()
    {
        var enricher = EnricherWithNotes();
        var request = ScanWith(enricher, "1.2.0-beta.1", "1.2.0") with { TracksPrerelease = true };

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.All(v => v.Enrichments.Count == 1)).IsTrue();
        _ = enricher.Received(1).EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.2.0-beta.1", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    private static IVersionEnricher EnricherWithNotes()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "- Notes", "https://example.com"));
        return enricher;
    }

    private ScanRequest ScanWith(IVersionEnricher enricher, params string[] versions) =>
        IntegrationScannerServiceSetup.ScanWith(
            _registrations, enricher, [.. versions.Select(v => new VersionInfo(v, Released))]);
}
