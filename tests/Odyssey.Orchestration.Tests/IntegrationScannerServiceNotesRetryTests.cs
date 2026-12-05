using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// Stored versions whose notes are still empty are enriched again, after the new versions and on the
/// same source budget.
/// </summary>
public sealed class IntegrationScannerServiceNotesRetryTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 02, 12, 00, 00, TimeSpan.Zero);
    private static readonly DateTime StoredReleasedAt = new(2026, 09, 01, 0, 0, 0, DateTimeKind.Utc);

    private readonly FakeScannerRegistrations _registrations = new();

    [Test]
    public async Task ScanAsync_AVersionAwaitingNotes_ReturnsWhatTheSourcesGaveIt()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.0.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "late notes"));

        var result = await Scan(enricher, awaitingNotes: ["1.0.0"], newVersions: ["1.2.0"]);

        await Assert.That(result.RecoveredEnrichments["1.0.0"].Single().Text).IsEqualTo("late notes");
        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.2.0"]);
    }

    [Test]
    public async Task ScanAsync_AVersionAwaitingNotesNoSourceAnswers_IsNotReturned()
    {
        var enricher = Substitute.For<IVersionEnricher>();

        var result = await Scan(enricher, awaitingNotes: ["1.0.0"]);

        await Assert.That(result.RecoveredEnrichments).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_AVersionAwaitingNotesLeftWithout_IsNotCountedInTheParkedSummary()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30)));

        var result = await Scan(enricher, awaitingNotes: ["1.0.0"], newVersions: ["1.2.0"]);

        await Assert.That(result.Parked).IsEquivalentTo([new ParkedSource(ScanSourceType.Changelog, EnrichmentEnding.RateLimited, 1)])
            .Because("the first scan already counted it; counting it again would report one loss twice");
    }

    [Test]
    public async Task ScanAsync_ASourceTheNewVersionsParked_IsNotAskedForAVersionAwaitingNotes()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("gone"));

        await Scan(enricher, awaitingNotes: ["1.0.0"], newVersions: ["1.2.0", "1.3.0"]);

        await enricher.DidNotReceive()
            .EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.0.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_AVersionAwaitingNotesTheDetectorDidNotList_IsAskedWithItsStoredPublishDate()
    {
        var enricher = Substitute.For<IVersionEnricher>();

        await Scan(enricher, awaitingNotes: ["1.0.0"], newVersions: ["1.2.0"]);

        await Assert.That(AskedPublishDateOf(enricher, "1.0.0")).IsEqualTo(StoredReleasedAt)
            .Because("the retry window needs the publish date, and an incremental scan's detector does not list a stored version");
    }

    [Test]
    public async Task ScanAsync_AVersionAwaitingNotesTheDetectorListed_IsAskedWithTheDetectedPublishDate()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var detectedAt = new DateTime(2026, 08, 20, 0, 0, 0, DateTimeKind.Utc);

        await Scan(enricher, ["1.0.0"], [new VersionInfo("1.0.0", detectedAt, IsRestatementCandidate: true)]);

        await Assert.That(AskedPublishDateOf(enricher, "1.0.0")).IsEqualTo(detectedAt)
            .Because("the stored date is the scan time when the registry gave none, so the registry's own date wins");
    }

    private static object? AskedPublishDateOf(IVersionEnricher enricher, string version) =>
        enricher.ReceivedCalls().Single(call => (string)call.GetArguments()[1]! == version).GetArguments()[2];

    private Task<ScanResult> Scan(
        IVersionEnricher enricher, IReadOnlyList<string> awaitingNotes, params string[] newVersions) =>
        Scan(enricher, awaitingNotes, [.. newVersions.Select((v, i) => new VersionInfo(v, Now.UtcDateTime.AddDays(i)))]);

    private Task<ScanResult> Scan(
        IVersionEnricher enricher, IReadOnlyList<string> awaitingNotes, IReadOnlyList<VersionInfo> detected)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(detected, Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", "1.1.0",
        [
            new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", null, Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo", null) { Credential = AuthCredential.None },
        ])
        {
            VersionsAwaitingNotes = awaitingNotes.ToDictionary(v => v, _ => (DateTime?)StoredReleasedAt),
        };

        return _registrations.CreateScanner(timeProvider: new FakeTimeProvider(Now))
            .ScanAsync(request, CancellationToken.None);
    }
}
