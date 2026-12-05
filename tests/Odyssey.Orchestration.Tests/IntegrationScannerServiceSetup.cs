using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// Scan requests the scanner's test classes share: one NuGet detector, and one changelog enricher with a
/// source id.
/// </summary>
internal static class IntegrationScannerServiceSetup
{
    public static readonly Guid ChangelogSourceId = Guid.NewGuid();

    public static ScanRequest TwoVersionScanWith(FakeScannerRegistrations registrations, IVersionEnricher enricher) =>
        ScanWith(registrations, enricher,
            new VersionInfo("1.2.0", new DateTime(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc)),
            new VersionInfo("1.3.0", new DateTime(2024, 01, 20, 0, 0, 0, DateTimeKind.Utc)));

    public static ScanRequest ThreeVersionScanWith(FakeScannerRegistrations registrations, IVersionEnricher enricher) =>
        ScanWith(registrations, enricher,
            new VersionInfo("1.2.0", new DateTime(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc)),
            new VersionInfo("1.3.0", new DateTime(2024, 01, 20, 0, 0, 0, DateTimeKind.Utc)),
            new VersionInfo("1.4.0", new DateTime(2024, 01, 25, 0, 0, 0, DateTimeKind.Utc)));

    /// <summary>
    /// Registers a NuGet detector that lists <paramref name="detectedVersions"/>, and <paramref name="enricher"/>
    /// as the changelog enricher, then returns a request with a source for each.
    /// </summary>
    public static ScanRequest ScanWith(
        FakeScannerRegistrations registrations, IVersionEnricher enricher, params VersionInfo[] detectedVersions)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(detectedVersions, Enumerated: true));
        registrations.AddDetector(NuGetEcosystem.Key, detector);
        registrations.AddEnricher(ScanSourceType.Changelog, enricher);

        return new ScanRequest(
            Guid.NewGuid(),
            "Test Integration",
            "nuget",
            "1.1.0",
            [
                new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
                new ConfiguredSource(
                    ScanSourceType.Changelog, "https://github.com/test/repo", SourceId: ChangelogSourceId) { Credential = AuthCredential.None }
            ]);
    }
}
