using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// Detectors pass version metadata as an opaque JSON string, so the scanner is where a malformed one first
/// meets a parser.
/// </summary>
public sealed class IntegrationScannerServiceMetadataTests
{
    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IIntegrationScanner _scanner;

    public IntegrationScannerServiceMetadataTests()
    {
        _scanner = _registrations.CreateScanner();
    }

    private void GivenDetectorReturns(params VersionInfo[] versions)
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(
                Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(versions, Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
    }

    private async Task<ScanResult> ScanAsync()
    {
        var source = new ConfiguredSource(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None };
        return await _scanner.ScanAsync(
            new ScanRequest(Guid.NewGuid(), "Serilog", "nuget", null, [source]),
            CancellationToken.None);
    }

    [Test]
    public async Task ScanAsync_WithValidMetadata_PopulatesDeltaMetadata()
    {
        GivenDetectorReturns(new VersionInfo("1.0.0", null, """{"nuget":{"isListed":true}}"""));

        var result = await ScanAsync();

        await Assert.That(result.Versions.Count).IsEqualTo(1);
        await Assert.That(result.Versions[0].Metadata?["nuget"]?["isListed"]?.GetValue<bool>()).IsTrue();
    }

    [Test]
    [Arguments("{not json")]
    [Arguments("")]
    public async Task ScanAsync_WithMalformedMetadata_ReturnsVersionWithoutMetadata(string metadata)
    {
        GivenDetectorReturns(new VersionInfo("1.0.0", null, metadata));

        var result = await ScanAsync();

        await Assert.That(result.Versions.Count).IsEqualTo(1);
        await Assert.That(result.Versions[0].Metadata).IsNull();
    }

    [Test]
    public async Task ScanAsync_WithOneMalformedMetadata_KeepsTheOtherVersions()
    {
        GivenDetectorReturns(
            new VersionInfo("1.0.0", null, "{not json"),
            new VersionInfo("2.0.0", null, """{"nuget":{"isListed":true}}"""));

        var result = await ScanAsync();

        await Assert.That(result.Versions.Select(v => v.VersionString)).IsEquivalentTo(["1.0.0", "2.0.0"])
            .Because("the parse runs after detection, outside the per-detector catch");
    }

    [Test]
    public async Task ScanAsync_WithNonObjectMetadata_ReturnsVersionWithoutMetadata()
    {
        GivenDetectorReturns(new VersionInfo("1.0.0", null, "[1,2,3]"));

        var result = await ScanAsync();

        await Assert.That(result.Versions[0].Metadata).IsNull()
            .Because("the pipeline reads properties off the metadata, so valid JSON that is not an object is unusable");
    }
}
