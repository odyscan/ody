using System.Collections.Concurrent;
using NSubstitute;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

/// <summary>
/// <see cref="IntegrationScannerService"/> is the only place a <see cref="ScanContext"/> and a
/// <see cref="SourceDescriptor"/> are built for a detector. Detector suites build their own, so a field
/// dropped here fails nowhere else.
/// </summary>
public sealed class IntegrationScannerServiceScanContextTests
{
    private const string ServiceIndexUrl = "https://api.nuget.org/v3/index.json";
    private static readonly Guid SourceId = Guid.Parse("0198f000-0000-7000-8000-000000000001");

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IIntegrationScanner _scanner;

    private readonly ConcurrentQueue<ScanContext> _contextsCapturedFromParallelDetectors = new();
    private SourceDescriptor? _capturedSource;

    public IntegrationScannerServiceScanContextTests()
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(
                Arg.Do<SourceDescriptor>(s => _capturedSource = s),
                Arg.Do<ScanContext>(_contextsCapturedFromParallelDetectors.Enqueue),
                Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(Array.Empty<VersionInfo>(), Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);

        _scanner = _registrations.CreateScanner();
    }

    private Task ScanAsync(ScanRequest request) => _scanner.ScanAsync(request, CancellationToken.None);

    private async Task<ScanContext> ScanAndCaptureContextAsync(ScanRequest request)
    {
        await ScanAsync(request);
        await Assert.That(_contextsCapturedFromParallelDetectors).IsNotEmpty();
        return _contextsCapturedFromParallelDetectors.First();
    }

    private static ConfiguredSource Source(
        string url = ServiceIndexUrl,
        string? packageId = "Serilog",
        AuthCredential? credential = null) =>
        new(ScanSourceType.NuGet, url, PackageId: packageId, SourceId: SourceId, Ecosystem: NuGetEcosystem.Key)
        {
            Credential = credential ?? AuthCredential.None
        };

    private static ScanRequest Request(
        ConfiguredSource source,
        string? afterVersion = null,
        bool includePrerelease = false) =>
        Request([source], afterVersion, includePrerelease);

    private static ScanRequest Request(
        IReadOnlyList<ConfiguredSource> sources,
        string? afterVersion = null,
        bool includePrerelease = false) =>
        new(Guid.NewGuid(), "Serilog Logging", "nuget", afterVersion, sources, includePrerelease);

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ScanAsync_WithIncludePrerelease_ForwardsItToTheDetector(bool includePrerelease)
    {
        var context = await ScanAndCaptureContextAsync(
            Request(Source(), includePrerelease: includePrerelease));

        await Assert.That(context.IncludePrerelease).IsEqualTo(includePrerelease);
    }

    [Test]
    public async Task ScanAsync_WithVersionsAwaitingMetadata_ForwardsThemToTheDetector()
    {
        var context = await ScanAndCaptureContextAsync(
            Request(Source(), afterVersion: "3.0.0") with { VersionsAwaitingMetadata = ["2.0.0"] });

        await Assert.That(context.VersionsAwaitingMetadata).IsEquivalentTo(["2.0.0"]);
    }

    [Test]
    public async Task ScanAsync_WithHeldVersions_ForwardsThemToTheDetector()
    {
        var context = await ScanAndCaptureContextAsync(
            Request(Source(), afterVersion: "3.0.0") with { HeldVersions = ["1.0.0", "3.0.0"] });

        await Assert.That(context.HeldVersions).IsEquivalentTo(["1.0.0", "3.0.0"]);
    }

    [Test]
    public async Task ScanAsync_WithAfterVersion_ForwardsItToTheDetector()
    {
        var context = await ScanAndCaptureContextAsync(Request(Source(), afterVersion: "1.2.3"));

        await Assert.That(context.AfterVersion).IsEqualTo("1.2.3");
    }

    [Test]
    public async Task ScanAsync_ForOneRequest_NamesTheIntegrationFromTheRequest()
    {
        var context = await ScanAndCaptureContextAsync(
            Request(Source(url: "https://user:secret@feed.internal/v3/index.json", packageId: null)));

        await Assert.That(context.IntegrationName).IsEqualTo("Serilog Logging")
            .Because("a source URL can carry credentials, and detectors are free to log this field");
    }

    [Test]
    public async Task ScanAsync_WithSeveralDetectors_GivesThemAllOneContextInstance()
    {
        await ScanAsync(Request([Source(), Source(url: "https://other.feed/index.json")]));

        await Assert.That(_contextsCapturedFromParallelDetectors.Count).IsEqualTo(2);
        var captured = _contextsCapturedFromParallelDetectors.ToArray();
        await Assert.That(ReferenceEquals(captured[0], captured[1])).IsTrue()
            .Because("a context built per detector would still compare equal as a record");
    }

    [Test]
    public async Task ScanAsync_SourceWithABaseline_ScansFromItInsteadOfTheIntegrationsOwn()
    {
        var source = Source() with { Baseline = new SourceBaseline("1.0.0") };

        var context = await ScanAndCaptureContextAsync(Request(source, afterVersion: "2.0.0"));

        await Assert.That(context.AfterVersion).IsEqualTo("1.0.0")
            .Because("a version stream compares against its own last version, not the newest of any stream");
        await Assert.That(context.IntegrationName).IsEqualTo("Serilog Logging");
    }

    [Test]
    public async Task ScanAsync_SourceWithAnEmptyStoredBaseline_ScansWithNoBaselineAtAll()
    {
        var source = Source() with { Baseline = new SourceBaseline(string.Empty) };

        var context = await ScanAndCaptureContextAsync(Request(source, afterVersion: "2.0.0"));

        await Assert.That(context.AfterVersion).IsNull()
            .Because("with the integration's baseline, a new stream reporting a version another stream already stored "
                + "would match it and never be recorded");
    }

    [Test]
    public async Task ScanAsync_SourceWithADetectorState_ForwardsItToTheDetector()
    {
        var source = Source() with { DetectorState = """{"rest-api":{"specHash":"abc"}}""" };

        var context = await ScanAndCaptureContextAsync(Request(source));

        await Assert.That(context.DetectorState).IsEqualTo("""{"rest-api":{"specHash":"abc"}}""");
    }

    [Test]
    public async Task ScanAsync_DetectorReturningAState_ReportsItForItsSource()
    {
        var registrations = new FakeScannerRegistrations();
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(VersionDetection.None with { DetectorState = "seen" });
        registrations.AddDetector(NuGetEcosystem.Key, detector);

        var result = await registrations.CreateScanner().ScanAsync(Request(Source()), CancellationToken.None);

        await Assert.That(result.DetectorStates[SourceId]).IsEqualTo("seen");
    }

    [Test]
    public async Task ScanAsync_DetectorReturningNoState_ReportsNoneForItsSource()
    {
        var result = await _scanner.ScanAsync(Request(Source()), CancellationToken.None);

        await Assert.That(result.DetectorStates).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_ForOneSource_ForwardsEveryDescriptorField()
    {
        var source = Source(credential: new AuthCredential("pat-123", CredentialScheme.ApiKey, "svc", "X-Api-Key"));

        await ScanAsync(Request(source));

        await Assert.That(_capturedSource).IsEqualTo(new SourceDescriptor(
            ScanSourceType.NuGet,
            ServiceIndexUrl,
            new AuthCredential("pat-123", CredentialScheme.ApiKey, "svc", "X-Api-Key"),
            PackageId: "Serilog",
            SourceId: SourceId))
            .Because("record equality makes a field added to either descriptor later fail here instead of being dropped");
    }
}
