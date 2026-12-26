using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>A version with no notes says why, and a parked source is handed up for the scan summary.</summary>
public sealed class IntegrationScannerServiceEnrichmentEndingTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 01, 12, 00, 00, TimeSpan.Zero);

    private readonly FakeScannerRegistrations _registrations = new();

    [Test]
    public async Task ScanAsync_WhenTheSourceAnswersNull_SaysItReturnedNothing()
    {
        var enricher = Substitute.For<IVersionEnricher>();

        var result = await Scan(enricher, "1.2.0");

        await Assert.That(result.Versions.Single().NoNotesReason).IsEqualTo("changelog: returned nothing");
        await Assert.That(result.Parked).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_WhenTheSourceGivesNotes_HasNoReason()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "notes"));

        var result = await Scan(enricher, "1.2.0");

        await Assert.That(result.Versions.Single().NoNotesReason).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_WhenARateLimitParksTheSource_SaysSoAndReportsTheParking()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30)));

        var result = await Scan(enricher, "1.2.0", "1.3.0");

        await Assert.That(result.Versions.Select(v => v.NoNotesReason))
            .IsEquivalentTo(["changelog: rate-limited", "changelog: rate-limited"]);
        await Assert.That(result.Parked).IsEquivalentTo([new ParkedSource(ScanSourceType.Changelog, EnrichmentEnding.RateLimited, 2)]);
    }

    [Test]
    public async Task ScanAsync_WhenFailuresParkTheSource_SaysUnreachableUntilParkedThenFailing()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("gone"));

        var result = await Scan(enricher, "1.2.0", "1.3.0", "1.4.0");

        await Assert.That(result.Versions.Select(v => v.NoNotesReason))
            .IsEquivalentTo(["changelog: unreachable", "changelog: unreachable", "changelog: failing"])
            .Because("a parked row uses the summary's word, so the two can be read against each other");
        await Assert.That(result.Parked).IsEquivalentTo([new ParkedSource(ScanSourceType.Changelog, EnrichmentEnding.Failing, 3)]);
    }

    /// <summary>
    /// Two sources of one type parked for one reason are one line of the summary, and a version both
    /// left without notes is counted once, not once per source.
    /// </summary>
    [Test]
    public async Task ScanAsync_WhenTwoSourcesOfOneTypePark_ReportsThemOnceWithDistinctVersions()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("gone"));
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        var result = await Scan(
            [
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/one", null) { Credential = AuthCredential.None },
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/two", null) { Credential = AuthCredential.None },
            ],
            "1.2.0", "1.3.0", "1.4.0");

        await Assert.That(result.Parked).IsEquivalentTo([new ParkedSource(ScanSourceType.Changelog, EnrichmentEnding.Failing, 3)]);
    }

    [Test]
    public async Task ScanAsync_WhenAnotherSourceGaveNotes_DoesNotCountTheVersionAgainstTheParkedOne()
    {
        var parkedEnricher = Substitute.For<IVersionEnricher>();
        parkedEnricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30)));
        var answeringEnricher = Substitute.For<IVersionEnricher>();
        answeringEnricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.GitHubReleases, "notes"));
        _registrations.AddEnricher(ScanSourceType.Changelog, parkedEnricher);
        _registrations.AddEnricher(ScanSourceType.GitHubReleases, answeringEnricher);

        var result = await Scan(
            [
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo", null) { Credential = AuthCredential.None },
                new ConfiguredSource(ScanSourceType.GitHubReleases, "https://github.com/test/repo", null) { Credential = AuthCredential.None },
            ],
            "1.2.0", "1.3.0");

        await Assert.That(result.Parked).IsEquivalentTo([new ParkedSource(ScanSourceType.Changelog, EnrichmentEnding.RateLimited, 0)]);
    }

    [Test]
    public async Task ScanAsync_WhenTheSourceReturnedNothingBeforeItParked_LeavesThatVersionOutOfTheParkedCount()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<string>(1) == "1.2.0"
                ? Task.FromResult<VersionEnrichment?>(null)
                : Task.FromException<VersionEnrichment?>(
                    new TransientHttpRequestException("rate-limited", retryAfter: Now.AddMinutes(30))));

        var result = await Scan(enricher, "1.2.0", "1.3.0");

        await Assert.That(result.Parked).IsEquivalentTo([new ParkedSource(ScanSourceType.Changelog, EnrichmentEnding.RateLimited, 1)])
            .Because("a source that returned nothing did answer, so parking it later did not cost that version its notes");
    }

    [Test]
    public async Task ScanAsync_WhenNoEnrichmentSourceIsConfigured_SaysSo()
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection([new VersionInfo("1.2.0", Now.UtcDateTime)], Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", "1.1.0",
            [new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", null, Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None }]);

        var result = await _registrations.CreateScanner().ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Single().NoNotesReason).IsEqualTo("no source configured");
    }

    [Test]
    public async Task ScanAsync_VersionOlderThanTheSourcesFirstVersion_IsBeforeItAndIsNotAsked()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "notes"));
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        var result = await Scan(
            [
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo", null)
                {
                    Credential = AuthCredential.None, FirstVersion = "1.3.0-pre1",
                },
            ],
            "1.2.0", "1.3.0-pre1", "1.3.0");

        await Assert.That(result.Versions.Select(v => v.NoNotesReason)).IsEquivalentTo(["changelog: before first version", "", ""])
            .Because("older versions name another repository, so this one's notes are not theirs");
        await enricher.DidNotReceive().EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), "1.2.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_VersionFromTheSourcesEndVersionOn_IsAfterItAndIsNotAsked()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "notes"));
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        var result = await Scan(
            [
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo", null)
                {
                    Credential = AuthCredential.None, EndVersion = "1.3.0",
                },
            ],
            "1.2.0", "1.3.0", "1.4.0");

        await Assert.That(result.Versions.Select(v => v.NoNotesReason))
            .IsEquivalentTo(["", "changelog: after last version", "changelog: after last version"])
            .Because("the package had moved to another repository by then");
        await enricher.Received(1).EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_SourceWithBothEnds_IsAskedOnlyBetweenThem()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "notes"));
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        var result = await Scan(
            [
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo", null)
                {
                    Credential = AuthCredential.None, FirstVersion = "1.3.0", EndVersion = "1.4.0",
                },
            ],
            "1.2.0", "1.3.0", "1.4.0");

        await Assert.That(result.Versions.Select(v => v.NoNotesReason))
            .IsEquivalentTo(["changelog: before first version", "", "changelog: after last version"]);
    }

    [Test]
    public async Task ScanAsync_NoSourceIsForTheVersion_TheReasonNamesThemAll()
    {
        _registrations.AddEnricher(ScanSourceType.Changelog, Substitute.For<IVersionEnricher>());

        var result = await Scan(
            [
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/before", null)
                {
                    Credential = AuthCredential.None, FirstVersion = "1.3.0", EndVersion = "1.4.0",
                },
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo", null)
                {
                    Credential = AuthCredential.None, FirstVersion = "1.4.0",
                },
            ],
            "1.2.0");

        await Assert.That(result.Versions.Single().NoNotesReason)
            .IsEqualTo("changelog: before first version; changelog: before first version");
    }

    [Test]
    public async Task ScanAsync_PackageMoved_TheReasonNamesOnlyTheRepositoryOfTheVersion()
    {
        _registrations.AddEnricher(ScanSourceType.Changelog, Substitute.For<IVersionEnricher>());

        var result = await Scan(
            [
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/before", null)
                {
                    Credential = AuthCredential.None, EndVersion = "1.3.0",
                },
                new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo", null)
                {
                    Credential = AuthCredential.None, FirstVersion = "1.3.0",
                },
            ],
            "1.2.0", "1.3.0");

        await Assert.That(result.Versions.Select(v => v.NoNotesReason))
            .IsEquivalentTo(["changelog: returned nothing", "changelog: returned nothing"]);
    }

    [Test]
    public async Task ScanAsync_SourceWithNoFirstVersion_EnrichesEveryVersion()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "notes"));

        var result = await Scan(enricher, "1.2.0", "1.3.0");

        await Assert.That(result.Versions.All(v => v.Enrichments.Count == 1)).IsTrue();
    }

    private Task<ScanResult> Scan(IVersionEnricher enricher, params string[] versions)
    {
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);
        return Scan([new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo", null) { Credential = AuthCredential.None }], versions);
    }

    private Task<ScanResult> Scan(IReadOnlyList<ConfiguredSource> enrichmentSources, params string[] versions)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(
                [.. versions.Select((v, i) => new VersionInfo(v, Now.UtcDateTime.AddDays(i)))], Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);

        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", "1.1.0",
        [
            new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", null, Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            .. enrichmentSources,
        ]);

        return _registrations.CreateScanner(timeProvider: new FakeTimeProvider(Now))
            .ScanAsync(request, CancellationToken.None);
    }
}
