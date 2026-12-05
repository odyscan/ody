using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// A detector returns every version its one fetch holds and flags the restatement candidates. The service
/// reads that flag; only unflagged versions are worth an enricher call.
/// </summary>
public sealed class IntegrationScannerServiceRestatementTests
{
    private readonly FakeScannerRegistrations _registrations = new();

    [Test]
    public async Task ScanAsync_VersionsTheDetectorFlagged_AreCandidatesRatherThanDeltas()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var request = ScanWith(
            enricher,
            afterVersion: "1.2.0",
            Candidate("1.0.0", 1),
            Candidate("1.2.0", 2),
            New("1.3.0", 3));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.3.0"]);
        await Assert.That(result.RestatementCandidates.Select(v => v.Version))
            .IsEquivalentTo(["1.0.0", "1.2.0"]);
    }

    [Test]
    public async Task ScanAsync_RestatementCandidates_AreNeverEnriched()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var request = ScanWith(
            enricher,
            afterVersion: "1.2.0",
            Candidate("1.0.0", 1),
            Candidate("1.2.0", 2),
            New("1.3.0", 3));

        await Scanner().ScanAsync(request, CancellationToken.None);

        await enricher.Received(1).EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.3.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
        await enricher.DidNotReceive().EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.0.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
        await enricher.DidNotReceive().EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_WithNothingFlagged_YieldsNoCandidates()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var request = ScanWith(
            enricher,
            afterVersion: null,
            New("1.0.0", 1),
            New("1.3.0", 3));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Count).IsEqualTo(2);
        await Assert.That(result.RestatementCandidates).IsEmpty();
    }

    /// <summary>
    /// A <c>1.1.0-beta</c> cut before a later <c>1.0.1</c> hotfix. Splitting again on semver would promote it
    /// and store its thin candidate metadata as a full version's.
    /// </summary>
    [Test]
    public async Task ScanAsync_CandidateSortingAboveTheFloor_StaysACandidate()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var request = ScanWith(
            enricher,
            afterVersion: "1.0.0",
            Candidate("1.1.0-beta", 1),
            New("1.0.1", 2));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.0.1"]);
        await Assert.That(result.RestatementCandidates.Select(v => v.Version))
            .IsEquivalentTo(["1.1.0-beta"]);
        await enricher.DidNotReceive().EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.1.0-beta", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A detector may report a version below the floor as new, such as a version number that went backwards
    /// or a hash that is not semver. A semver filter would drop it.
    /// </summary>
    [Test]
    public async Task ScanAsync_NewVersionBelowTheFloor_IsStillADelta()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var request = ScanWith(enricher, afterVersion: "2.0.0", New("1.9.0", 1));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.9.0"]);
        await Assert.That(result.RestatementCandidates).IsEmpty();
    }

    private static VersionInfo New(string version, int day) =>
        new(version, Released(day));

    private static VersionInfo Candidate(string version, int day) =>
        new(version, Released(day), Metadata: null, IsRestatementCandidate: true);

    private static DateTime Released(int day) =>
        new(2024, 01, day, 0, 0, 0, DateTimeKind.Utc);

    private IIntegrationScanner Scanner() =>
        _registrations.CreateScanner();

    private ScanRequest ScanWith(
        IVersionEnricher enricher, string? afterVersion, params VersionInfo[] detectedVersions)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(
                Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(detectedVersions, Enumerated: true));

        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        return new ScanRequest(
            Guid.NewGuid(),
            "Test Integration",
            "nuget",
            afterVersion,
            [
                new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo") { Credential = AuthCredential.None },
            ]);
    }
}
