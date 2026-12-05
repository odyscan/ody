using Microsoft.Extensions.Logging;
using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// A candidate the store does not hold, above the lowest version it does, is a backport: enriched like a new
/// version, with a transition from the version just below it.
/// </summary>
public sealed class IntegrationScannerServiceBackportTests
{
    private readonly FakeScannerRegistrations _registrations = new();

    [Test]
    public async Task ScanAsync_UnheldCandidateAboveTheLowestHeld_IsEnrichedAsABackport()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var request = ScanWith(
            enricher,
            held: ["1.1.11", "4.0.1"],
            Candidate("1.1.11"), Candidate("1.1.12"), Candidate("4.0.1"));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports.Select(b => b.VersionString)).IsEquivalentTo(["1.1.12"]);
        await Assert.That(result.Versions).IsEmpty();
        await Assert.That(result.RestatementCandidates.Select(c => c.Version)).IsEquivalentTo(["1.1.11", "4.0.1"]);
        await enricher.Received(1).EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.1.12", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_Backport_TransitionsFromTheVersionJustBelowIt()
    {
        var request = ScanWith(
            Substitute.For<IVersionEnricher>(),
            held: ["1.1.11", "2.0.0", "4.0.1"],
            Candidate("1.1.12"), Candidate("1.1.13"), Candidate("2.0.1"));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports.Select(b => (b.VersionString, b.TransitionDirective!.FromVersion)))
            .IsEquivalentTo([("1.1.12", "1.1.11"), ("1.1.13", "1.1.12"), ("2.0.1", "2.0.0")], CollectionOrdering.Matching);
        await Assert.That(result.Backports.Select(b =>
                (b.TransitionDirective!.ForceBreaking, OwnMetadata: b.TransitionDirective.TransitionMetadata is not null)))
            .IsEquivalentTo([(false, false), (false, false), (false, false)]);
    }

    [Test]
    public async Task ScanAsync_NewVersionAndBackport_SplitsThemAndEnrichesTheNewOneFirst()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var request = ScanWith(
            enricher,
            held: ["1.1.11", "4.0.1"],
            Candidate("1.1.12"), new VersionInfo("4.1.0", new DateTime(2024, 2, 1, 0, 0, 0, DateTimeKind.Utc)));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["4.1.0"]);
        await Assert.That(result.Backports.Select(b => b.VersionString)).IsEquivalentTo(["1.1.12"]);
        await Assert.That(result.Versions.Single().TransitionDirective).IsNull();
        Received.InOrder(() =>
        {
            enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "4.1.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
            enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "1.1.12", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task ScanAsync_CandidateBelowTheLowestHeld_StaysACandidate()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        var request = ScanWith(enricher, held: ["4.0.1"], Candidate("1.0.0"), Candidate("4.0.1"));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports).IsEmpty()
            .Because("history from before the first scan is no backport: nobody runs it, or a row would hold it");
        await Assert.That(result.RestatementCandidates.Select(c => c.Version)).IsEquivalentTo(["1.0.0", "4.0.1"]);
        await enricher.DidNotReceive().EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_CandidateHeldInAnotherCase_IsNoBackport()
    {
        var request = ScanWith(
            Substitute.For<IVersionEnricher>(),
            held: ["1.0.0", "1.1.0-beta", "2.0.0"],
            Candidate("1.1.0-BETA"));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports).IsEmpty();
        await Assert.That(result.RestatementCandidates.Select(c => c.Version)).IsEquivalentTo(["1.1.0-BETA"]);
    }

    [Test]
    public async Task ScanAsync_MoreBackportsThanTheLimit_KeepsTheHighestAndLeavesTheRestAsCandidates()
    {
        var request = ScanWith(
            Substitute.For<IVersionEnricher>(),
            held: ["1.0.0", "2.0.0"],
            [.. Enumerable.Range(1, 12).Select(patch => Candidate($"1.0.{patch}"))]);

        var logger = new CapturingLogger<IntegrationScannerService>();

        var result = await _registrations.CreateScanner(logger).ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports.Select(b => b.VersionString))
            .IsEquivalentTo(Enumerable.Range(3, 10).Select(patch => $"1.0.{patch}"), CollectionOrdering.Matching);
        await Assert.That(result.RestatementCandidates.Select(c => c.Version)).IsEquivalentTo(["1.0.1", "1.0.2"]);
        await Assert.That(logger.Messages(LogLevel.Information).Single(m => m.Contains("backport"))).Contains("has 2 backport(s)");
    }

    [Test]
    public async Task ScanAsync_BackportsUpToTheLimit_LogsNothingLeftOver()
    {
        var request = ScanWith(
            Substitute.For<IVersionEnricher>(),
            held: ["1.0.0", "2.0.0"],
            [.. Enumerable.Range(1, 10).Select(patch => Candidate($"1.0.{patch}"))]);
        var logger = new CapturingLogger<IntegrationScannerService>();

        var result = await _registrations.CreateScanner(logger).ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports.Count).IsEqualTo(10);
        await Assert.That(logger.Messages(LogLevel.Information).Where(m => m.Contains("backport"))).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_PrereleaseBackportOnAStableOnlyScan_StaysACandidate()
    {
        var request = ScanWith(
            Substitute.For<IVersionEnricher>(),
            held: ["1.0.0", "2.0.0"],
            Candidate("1.1.0-beta.1"), Candidate("1.1.0"));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports.Select(b => b.VersionString)).IsEquivalentTo(["1.1.0"]);
        await Assert.That(result.RestatementCandidates.Select(c => c.Version)).IsEquivalentTo(["1.1.0-beta.1"])
            .Because("a detector keeps prerelease candidates on a stable-only scan, so a held prerelease's metadata stays current");
    }

    [Test]
    public async Task ScanAsync_PrereleaseBackportWithPrereleasesIncluded_IsABackport()
    {
        var request = ScanWith(
            Substitute.For<IVersionEnricher>(),
            held: ["1.0.0", "2.0.0"],
            Candidate("1.1.0-beta.1"), Candidate("1.1.0")) with
        { IncludePrerelease = true };

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports.Select(b => b.VersionString)).IsEquivalentTo(["1.1.0-beta.1", "1.1.0"]);
    }

    [Test]
    public async Task ScanAsync_BackportAboveTheUntilVersion_StaysACandidate()
    {
        var request = ScanWith(
            Substitute.For<IVersionEnricher>(),
            held: ["1.0.0", "2.0.0"],
            Candidate("1.0.1"), Candidate("1.0.2")) with
        { UntilVersion = "1.0.1" };

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports.Select(b => b.VersionString)).IsEquivalentTo(["1.0.1"])
            .Because("a pinned range bounds a backport as it bounds a new version");
        await Assert.That(result.RestatementCandidates.Select(c => c.Version)).IsEquivalentTo(["1.0.2"]);
    }

    [Test]
    public async Task ScanAsync_WithNothingHeld_FindsNoBackports()
    {
        var request = ScanWith(Substitute.For<IVersionEnricher>(), held: [], Candidate("1.0.0"), Candidate("1.0.1"));

        var result = await Scanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Backports).IsEmpty()
            .Because("a scan that holds nothing must spend no enrichment on the versions below its baseline");
        await Assert.That(result.RestatementCandidates.Count).IsEqualTo(2);
    }

    private static VersionInfo Candidate(string version) =>
        new(version, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), Metadata: null, IsRestatementCandidate: true);

    private IIntegrationScanner Scanner() =>
        _registrations.CreateScanner();

    private ScanRequest ScanWith(
        IVersionEnricher enricher, IReadOnlyList<string> held, params VersionInfo[] detectedVersions)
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
            AfterVersion: "4.0.1",
            [
                new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo") { Credential = AuthCredential.None },
            ])
        {
            HeldVersions = held,
        };
    }
}
