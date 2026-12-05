using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Npm;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Abstractions.Versioning;
using TUnit.Assertions.Enums;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// The whole scan through real source routing: detect new versions, enrich them with what changed, and
/// return a result ready for the report writer.
/// </summary>
public sealed class IntegrationScannerE2ETests
{
    private const string ChangelogUrl = "https://github.com/stripe/stripe-node/blob/master/CHANGELOG.md";

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IIntegrationScanner _scanner;

    public IntegrationScannerE2ETests()
    {
        _scanner = _registrations.CreateScanner();
    }

    [Test]
    public async Task ScanAsync_CompleteWorkflow_DetectsNewVersionsWithChangelogDetails()
    {
        _registrations.AddDetector(NuGetEcosystem.Key, DetectorReturning(
            new VersionInfo("2024-01-01", Released(2024, 01, 01), IsRestatementCandidate: true),
            new VersionInfo("2024-02-01", Released(2024, 02, 01)),
            new VersionInfo("2024-03-01", Released(2024, 03, 01))));

        var enricher = Substitute.For<IVersionEnricher>();
        GivenChangelog(enricher, "2024-02-01", """
            ## [2024-02-01] - 2024-02-01
            - Added new /v1/payment_intents endpoint
            - Added support for cryptocurrency payments
            - Deprecated /v1/charges endpoint (sunset: 2024-06-01)
            - Updated Customer object: added 'tax_id' field
            """);
        GivenChangelog(enricher, "2024-03-01", """
            ## [2024-03-01] - 2024-03-01
            - BREAKING: Changed authentication from Basic to Bearer token
            - Added webhook support for payment failures
            - Improved error messages for declined cards
            - Removed /v1/beta/test endpoint
            """);
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        var scanRequest = new ScanRequest(
            IntegrationId: Guid.Parse("00000000-0000-0000-0000-000000000001"),
            IntegrationName: "Stripe Payments API",
            Ecosystem: NuGetEcosystem.Key,
            AfterVersion: "2024-01-01",
            Sources: [NuGetSource(), ChangelogSource()]);

        var scanResult = await _scanner.ScanAsync(scanRequest, CancellationToken.None);

        await Assert.That(scanResult).IsNotNull();
        await Assert.That(scanResult.Versions.Select(v => v.VersionString))
            .IsEquivalentTo(["2024-02-01", "2024-03-01"], CollectionOrdering.Matching);

        var versionFeb = scanResult.Versions[0];
        await Assert.That(versionFeb.ReleaseDate).IsEqualTo(Released(2024, 02, 01));
        await Assert.That(versionFeb.Enrichments).IsNotNull();
        await Assert.That(versionFeb.Enrichments.Count).IsGreaterThan(0);

        var febChangelog = versionFeb.Enrichments[0];
        await Assert.That(febChangelog.Text).Contains("Added new /v1/payment_intents endpoint");
        await Assert.That(febChangelog.Text).Contains("cryptocurrency payments");
        await Assert.That(febChangelog.Text).Contains("Deprecated /v1/charges endpoint");
        await Assert.That(febChangelog.Text).Contains("Customer object: added 'tax_id' field");
        await Assert.That(febChangelog.SourceType).IsEqualTo(ScanSourceType.Changelog);
        await Assert.That(febChangelog.Url).Contains("CHANGELOG.md");

        var versionMar = scanResult.Versions[1];
        await Assert.That(versionMar.ReleaseDate).IsEqualTo(Released(2024, 03, 01));
        await Assert.That(versionMar.Enrichments).IsNotNull();
        await Assert.That(versionMar.Enrichments.Count).IsGreaterThan(0);

        var marChangelog = versionMar.Enrichments[0];
        await Assert.That(marChangelog.Text).Contains("BREAKING");
        await Assert.That(marChangelog.Text).Contains("authentication from Basic to Bearer token");
        await Assert.That(marChangelog.Text).Contains("webhook support");
        await Assert.That(marChangelog.Text).Contains("Removed /v1/beta/test endpoint");

        await Assert.That(scanResult.Versions.All(v => v.Enrichments.Count > 0)).IsTrue();
    }

    [Test]
    public async Task ScanAsync_MultipleDetectors_DeduplicatesAndUnionsVersions()
    {
        VersionInfo[] sameVersions =
        [
            new("1.0.0", Released(2024, 01, 01)),
            new("1.1.0", Released(2024, 01, 15)),
            new("1.2.0", Released(2024, 02, 01)),
        ];
        _registrations.AddDetector(NuGetEcosystem.Key, DetectorReturning(sameVersions));
        _registrations.AddDetector(NpmEcosystem.Key, DetectorReturning(sameVersions));

        var scanRequest = new ScanRequest(
            Guid.NewGuid(),
            "Stripe API",
            "mixed",
            null,
            [
                NuGetSource(),
                new ConfiguredSource(ScanSourceType.Npm, "https://registry.npmjs.org/stripe", Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None },
            ]);

        var scanResult = await _scanner.ScanAsync(scanRequest, CancellationToken.None);

        await Assert.That(scanResult.Versions.Select(v => v.VersionString))
            .IsEquivalentTo(["1.0.0", "1.1.0", "1.2.0"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// The scanner reports the versions its detector left unflagged and carries the flagged ones as restatement
    /// candidates. AfterVersion is the detector's rule, not this service's.
    /// </summary>
    [Test]
    public async Task ScanAsync_WithAfterVersion_ReportsOnlyTheVersionsTheDetectorLeftUnflagged()
    {
        _registrations.AddDetector(NuGetEcosystem.Key, DetectorReturning(
            new VersionInfo("1.0.0", Released(2024, 01, 01), IsRestatementCandidate: true),
            new VersionInfo("1.1.0", Released(2024, 01, 15), IsRestatementCandidate: true),
            new VersionInfo("1.2.0", Released(2024, 02, 01), IsRestatementCandidate: true),
            new VersionInfo("1.3.0", Released(2024, 02, 15)),
            new VersionInfo("1.4.0", Released(2024, 03, 01))));

        var scanRequest = new ScanRequest(Guid.NewGuid(), "Stripe API", "nuget", AfterVersion: "1.2.0", [NuGetSource()]);

        var scanResult = await _scanner.ScanAsync(scanRequest, CancellationToken.None);

        await Assert.That(scanResult.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.3.0", "1.4.0"]);
        await Assert.That(scanResult.Versions.All(v => VersionNormalizer.IsNewerThan(v.VersionString, "1.2.0"))).IsTrue();
    }

    [Test]
    public async Task ScanAsync_EnricherFails_VersionsStillReturned()
    {
        _registrations.AddDetector(NuGetEcosystem.Key, DetectorReturning(new VersionInfo("1.1.0", Released(2024, 01, 15))));

        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(
                Arg.Any<SourceDescriptor>(),
                Arg.Any<string>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromException<VersionEnrichment?>(new HttpRequestException("Network error")));
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        var scanRequest = new ScanRequest(Guid.NewGuid(), "Stripe API", "nuget", null, [NuGetSource(), ChangelogSource()]);

        var scanResult = await _scanner.ScanAsync(scanRequest, CancellationToken.None);

        await Assert.That(scanResult.Versions.Count).IsEqualTo(1);
        await Assert.That(scanResult.Versions[0].VersionString).IsEqualTo("1.1.0");
        await Assert.That(scanResult.Versions[0].Enrichments).IsNotNull();
        await Assert.That(scanResult.Versions[0].Enrichments.Count).IsEqualTo(0);
    }

    private static DateTime Released(int year, int month, int day) =>
        new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    private static IVersionDetector DetectorReturning(params VersionInfo[] versions)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(
                Arg.Any<SourceDescriptor>(),
                Arg.Any<ScanContext>(),
                Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(versions, Enumerated: true));
        return detector;
    }

    private static void GivenChangelog(IVersionEnricher enricher, string version, string text) =>
        enricher.EnrichVersionAsync(
                Arg.Any<SourceDescriptor>(),
                Arg.Is<string>(v => v == version),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, text, ChangelogUrl));

    private static ConfiguredSource NuGetSource() =>
        new(ScanSourceType.NuGet, "Stripe.net", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None };

    private static ConfiguredSource ChangelogSource() =>
        new(ScanSourceType.Changelog, "https://github.com/stripe/stripe-node") { Credential = AuthCredential.None };
}
