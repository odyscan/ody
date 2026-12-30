using NSubstitute;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Npm;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class IntegrationScannerServiceDetectionTests
{
    private readonly FakeScannerRegistrations _registrations = new();
    private readonly CapturingLogger<IntegrationScannerService> _logger = new();
    private readonly IIntegrationScanner _scanner;

    public IntegrationScannerServiceDetectionTests()
    {
        _scanner = _registrations.CreateScanner(_logger);
    }

    [Test]
    public async Task ScanAsync_WithMultipleDetectors_DeduplicatesVersions()
    {
        var mockNuGetDetector = Substitute.For<IVersionDetector>();
        mockNuGetDetector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(new[]
            {
                new VersionInfo("1.0.0", new DateTime(2024, 01, 01, 0, 0, 0, DateTimeKind.Utc)),
                new VersionInfo("1.1.0", new DateTime(2024, 01, 10, 0, 0, 0, DateTimeKind.Utc))
            }, Enumerated: true));

        var mockNpmDetector = Substitute.For<IVersionDetector>();
        mockNpmDetector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(new[]
            {
                new VersionInfo("1.0.0", new DateTime(2024, 01, 01, 0, 0, 0, DateTimeKind.Utc)),
                new VersionInfo("1.1.0", new DateTime(2024, 01, 10, 0, 0, 0, DateTimeKind.Utc))
            }, Enumerated: true));

        _registrations.AddDetector(NuGetEcosystem.Key, mockNuGetDetector);
        _registrations.AddDetector(NpmEcosystem.Key, mockNpmDetector);

        var sources = new[]
        {
            new ConfiguredSource(ScanSourceType.NuGet, "TestPackage", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.Npm, "https://registry.npmjs.org", Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None }
        };
        var request = new ScanRequest(Guid.NewGuid(), "Test", "mixed", null, sources);

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.0.0", "1.1.0"]);
    }

    [Test]
    public async Task ScanAsync_DuplicateVersionsBothDated_KeepsTheFirst()
    {
        var first = new DateTime(2024, 01, 01, 0, 0, 0, DateTimeKind.Utc);
        var second = new DateTime(2024, 02, 01, 0, 0, 0, DateTimeKind.Utc);

        var result = await ScanDetectedAsync(new VersionInfo("1.0.0", first), new VersionInfo("1.0.0", second));

        await Assert.That(result.Versions.Single().ReleaseDate).IsEqualTo(first);
    }

    [Test]
    public async Task ScanAsync_DuplicateVersionsOnlyTheLaterDated_KeepsTheDatedOne()
    {
        var dated = new DateTime(2024, 02, 01, 0, 0, 0, DateTimeKind.Utc);

        var result = await ScanDetectedAsync(new VersionInfo("1.0.0", null), new VersionInfo("1.0.0", dated));

        await Assert.That(result.Versions.Single().ReleaseDate).IsEqualTo(dated);
    }

    [Test]
    public async Task ScanAsync_AVersionOverTheLengthLimit_IsSkippedAndTheRestAreKept()
    {
        var longest = "1.0.0-" + new string('a', VersionBounds.MaxVersionLength - "1.0.0-".Length);

        var result = await ScanDetectedAsync(new VersionInfo(longest, null), new VersionInfo(longest + "a", null));

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo([longest]);
        await Assert.That(_logger.Warnings).Count().IsEqualTo(1);
    }

    private Task<ScanResult> ScanDetectedAsync(params VersionInfo[] versions)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(versions, Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        var sources = new[]
        {
            new ConfiguredSource(ScanSourceType.NuGet, "TestPackage", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
        };

        return _scanner.ScanAsync(new ScanRequest(Guid.NewGuid(), "Test", "nuget", null, sources), CancellationToken.None);
    }

    [Test]
    public async Task ScanAsync_WithAfterVersion_HonoursTheDetectorsSplit()
    {
        var mockDetector = Substitute.For<IVersionDetector>();
        mockDetector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(new[]
            {
                new VersionInfo("1.0.0", new DateTime(2024, 01, 01, 0, 0, 0, DateTimeKind.Utc),
                    IsRestatementCandidate: true),
                new VersionInfo("1.1.0", new DateTime(2024, 01, 10, 0, 0, 0, DateTimeKind.Utc),
                    IsRestatementCandidate: true),
                new VersionInfo("1.2.0", new DateTime(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc)),
                new VersionInfo("1.3.0", new DateTime(2024, 01, 20, 0, 0, 0, DateTimeKind.Utc))
            }, Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, mockDetector);

        var sources = new[] { new ConfiguredSource(ScanSourceType.NuGet, "TestPackage", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None } };
        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", "1.1.0", sources);

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.2.0", "1.3.0"]);
    }

    [Test]
    public async Task ScanAsync_WithUntilVersion_DropsNewerVersionsBeforeEnrichingThem()
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(
                [new VersionInfo("1.2.0", null), new VersionInfo("1.3.0", null), new VersionInfo("2.0.0", null)],
                Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Changelog, "notes", "https://example.test"));
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);
        var sources = new[]
        {
            new ConfiguredSource(ScanSourceType.NuGet, "TestPackage", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo") { Credential = AuthCredential.None },
        };
        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", "1.1.0", sources) { UntilVersion = "1.3.0" };

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.2.0", "1.3.0"]);
        await enricher.DidNotReceive().EnrichVersionAsync(Arg.Any<SourceDescriptor>(), "2.0.0", Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_VersionsAreSortedAscending()
    {
        var mockDetector = Substitute.For<IVersionDetector>();
        mockDetector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(new[]
            {
                new VersionInfo("1.3.0", new DateTime(2024, 01, 20, 0, 0, 0, DateTimeKind.Utc)),
                new VersionInfo("1.0.0", new DateTime(2024, 01, 01, 0, 0, 0, DateTimeKind.Utc)),
                new VersionInfo("1.2.0", new DateTime(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc)),
                new VersionInfo("1.1.0", new DateTime(2024, 01, 10, 0, 0, 0, DateTimeKind.Utc))
            }, Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, mockDetector);

        var sources = new[] { new ConfiguredSource(ScanSourceType.NuGet, "TestPackage", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None } };
        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", null, sources);

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Versions).IsNotNull();
        await Assert.That(result.Versions.Count).IsEqualTo(4);

        await Assert.That(result.Versions[0].VersionString).IsEqualTo("1.0.0");
        await Assert.That(result.Versions[1].VersionString).IsEqualTo("1.1.0");
        await Assert.That(result.Versions[2].VersionString).IsEqualTo("1.2.0");
        await Assert.That(result.Versions[3].VersionString).IsEqualTo("1.3.0");
    }
}
