using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Npm;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// Whether a scan may speak for what it did <em>not</em> find. A detector answers for its response; this
/// service also answers for the feed, since a private mirror serves only the subset its owner set up.
/// </summary>
public sealed class IntegrationScannerServiceStandingTests
{
    private const string PublicFeed = "https://api.nuget.org/v3/index.json";
    private const string PrivateFeed = "https://pkgs.contoso.com/v3/index.json";

    private readonly FakeScannerRegistrations _registrations = new();

    [Test]
    public async Task ScanAsync_WhenTheDetectorEnumeratedAPublicRegistry_TheScanEnumerated()
    {
        var result = await Scan(feedUrl: PublicFeed, detectorEnumerated: true);

        await Assert.That(result.Enumerated).IsTrue();
    }

    [Test]
    public async Task ScanAsync_WhenTheDetectorCouldNotEnumerate_NeitherDidTheScan()
    {
        var result = await Scan(feedUrl: PublicFeed, detectorEnumerated: false);

        await Assert.That(result.Enumerated).IsFalse();
    }

    [Test]
    public async Task ScanAsync_WhenTheFeedIsNotAKnownPublicRegistry_TheScanDidNotEnumerate()
    {
        var result = await Scan(feedUrl: PrivateFeed, detectorEnumerated: true);

        await Assert.That(result.Enumerated).IsFalse()
            .Because("a version missing from a private mirror is not missing from the registry, and mistaking one for the other grades Critical");
    }

    [Test]
    public async Task ScanAsync_WhenOneOfTwoSourcesCouldNotEnumerate_TheScanDidNotEnumerate()
    {
        var enumerating = Detector(enumerated: true);
        var blind = Detector(enumerated: false);
        _registrations.AddDetector(NuGetEcosystem.Key, enumerating);
        _registrations.AddDetector(NpmEcosystem.Key, blind);

        var result = await Scanner().ScanAsync(
            Request([
                new ConfiguredSource(ScanSourceType.NuGet, PublicFeed, Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
                new ConfiguredSource(ScanSourceType.Npm, "https://registry.npmjs.org", Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None },
            ]),
            CancellationToken.None);

        await Assert.That(result.Enumerated).IsFalse()
            .Because("a version carries no source, so one absent from a single source would look gone");
    }

    [Test]
    public async Task ScanAsync_WithNoDetectorForTheEcosystem_TheScanDidNotEnumerate()
    {
        var result = await Scanner().ScanAsync(
            Request([new ConfiguredSource(ScanSourceType.NuGet, PublicFeed, Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None }]),
            CancellationToken.None);

        await Assert.That(result.Enumerated).IsFalse()
            .Because("a wiring mistake must not read as \"the registry offers nothing\", which grades Critical");
    }

    private async Task<ScanResult> Scan(string feedUrl, bool detectorEnumerated)
    {
        var detector = Detector(detectorEnumerated);
        _registrations.AddDetector(NuGetEcosystem.Key, detector);

        return await Scanner().ScanAsync(
            Request([new ConfiguredSource(ScanSourceType.NuGet, feedUrl, Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None }]),
            CancellationToken.None);
    }

    private static IVersionDetector Detector(bool enumerated)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(
                Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(
                [new VersionInfo("1.0.0", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc))],
                enumerated));
        return detector;
    }

    private static ScanRequest Request(IReadOnlyList<ConfiguredSource> sources) =>
        new(Guid.NewGuid(), "Test Integration", "nuget", null, sources);

    private IIntegrationScanner Scanner() =>
        _registrations.CreateScanner();
}
