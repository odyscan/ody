using NSubstitute;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet;
using Odyssey.Npm;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class IntegrationScannerServiceScanAsyncTests
{
    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IIntegrationScanner _scanner;

    public IntegrationScannerServiceScanAsyncTests()
    {
        _scanner = _registrations.CreateScanner();
    }

    [Test]
    public async Task ScanAsync_WithNoSources_ReturnsEmptyResult()
    {
        var sources = Array.Empty<ConfiguredSource>();
        var request = new ScanRequest(Guid.NewGuid(), "Test", "none", null, sources);

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Versions).IsEmpty();
    }

    [Test]
    public async Task ScanAsync_NoSourceReachesADetector_LogsWarning()
    {
        var logger = new CapturingLogger<IntegrationScannerService>();
        var scanner = _registrations.CreateScanner(logger);
        var sources = new[]
        {
            new ConfiguredSource(
                ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
        };
        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", null, sources);

        var result = await scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions).IsEmpty();
        await Assert.That(logger.Warnings).HasSingleItem()
            .Because("with every source dropped the result looks exactly like a clean poll, and only this warning tells them apart");
        await Assert.That(logger.Warnings.Single()).Contains("nuget");
    }

    [Test]
    public async Task ScanAsync_ASourceNamingAnUnhandledEcosystem_IsNotPolled()
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(new[] { new VersionInfo("1.0.0", null) }, Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        var sources = new[]
        {
            new ConfiguredSource(ScanSourceType.NuGet, "TestPackage", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.Npm, "https://registry.npmjs.org", Ecosystem: "cargo") { Credential = AuthCredential.None },
        };

        var result = await _scanner.ScanAsync(
            new ScanRequest(Guid.NewGuid(), "Test", "mixed", null, sources), CancellationToken.None);

        await Assert.That(result.Versions.Count).IsEqualTo(1)
            .Because("to routing, an unhandled ecosystem looks like an enrichment source, so the scan carries on with the rest");
        _ = detector.Received(1).DetectVersionsAsync(
            Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_WithOnlyEnrichers_ReturnsEmptyResult()
    {
        var enricher = Substitute.For<IVersionEnricher>();
        _registrations.AddEnricher(ScanSourceType.Changelog, enricher);
        var sources = new[] { new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo") { Credential = AuthCredential.None } };
        var request = new ScanRequest(Guid.NewGuid(), "Test", "changelog", null, sources);

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result.Versions).IsEmpty();
        _ = enricher.DidNotReceive().EnrichVersionAsync(
            Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ScanAsync_WithCancelledToken_Cancels()
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromCanceled<VersionDetection>(call.Arg<CancellationToken>()));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        var sources = new[] { new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None } };
        var request = new ScanRequest(Guid.NewGuid(), "Test", "nuget", null, sources);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(async () => await _scanner.ScanAsync(request, cts.Token)).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task ScanAsync_WhenDetectorsFaultDuringCancellation_LogsEachFault()
    {
        using var cancellation = new CancellationTokenSource();
        var logger = new CapturingLogger<IntegrationScannerService>();
        var scanner = _registrations.CreateScanner(logger);
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns<Task<VersionDetection>>(_ =>
            {
                cancellation.Cancel();
                throw new InvalidOperationException("feed down");
            });
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        var sources = new[]
        {
            new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.NuGet, "Serilog", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
        };

        await Assert.That(async () => await scanner.ScanAsync(
            new ScanRequest(Guid.NewGuid(), "Test", "nuget", null, sources), cancellation.Token)).ThrowsException();

        await Assert.That(logger.Warnings.Count(w => w.Contains($"Version detector {FaultedOnCancelMessage}"))).IsEqualTo(2)
            .Because("Task.WhenAll throws only the first fault, so the others would go unlogged");
    }

    [Test]
    public async Task ScanAsync_WhenEnrichersFaultDuringCancellation_LogsEachFault()
    {
        using var cancellation = new CancellationTokenSource();
        var logger = new CapturingLogger<IntegrationScannerService>();
        var scanner = _registrations.CreateScanner(logger);
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection([new VersionInfo("1.2.0", null)], Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        var asked = 0;
        var cancelled = new TaskCompletionSource();
        _registrations.AddEnricher(ScanSourceType.Changelog, new FakeVersionEnricher(async _ =>
        {
            if (Interlocked.Increment(ref asked) == 2)
            {
                await cancellation.CancelAsync();
                cancelled.SetResult();
            }

            await cancelled.Task;
            throw new InvalidOperationException("changelog down");
        }));
        var sources = new[]
        {
            new ConfiguredSource(ScanSourceType.NuGet, "Newtonsoft.Json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/one") { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/two") { Credential = AuthCredential.None },
        };

        await Assert.That(async () => await scanner.ScanAsync(
            new ScanRequest(Guid.NewGuid(), "Test", "nuget", "1.1.0", sources), cancellation.Token))
            .ThrowsExactly<InvalidOperationException>();

        await Assert.That(logger.Warnings.Count(w => w.Contains($"Enricher {FaultedOnCancelMessage}"))).IsEqualTo(2);
    }

    private const string FaultedOnCancelMessage = "failed while the scan was being cancelled";

    [Test]
    public async Task ScanAsync_ASourceWithBothADetectorAndAnEnricher_IsPolledAndRead()
    {
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(new[] { new VersionInfo("1.0.0", null) }, Enumerated: true));
        var enricher = Substitute.For<IVersionEnricher>();
        enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(new VersionEnrichment(ScanSourceType.Custom, "- Fixed", "https://..."));
        _registrations.AddDetector(NuGetEcosystem.Key, detector);
        _registrations.AddEnricher(ScanSourceType.NuGet, enricher);
        var sources = new[] { new ConfiguredSource(ScanSourceType.NuGet, "TestPackage", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None } };

        var result = await _scanner.ScanAsync(
            new ScanRequest(Guid.NewGuid(), "Test", "nuget", null, sources), CancellationToken.None);

        await Assert.That(result.Versions.Count).IsEqualTo(1);
        await Assert.That(enricher.ReceivedCalls().Select(call => (string)call.GetArguments()[1]!)).IsEquivalentTo(["1.0.0"])
            .Because("detection routes on the ecosystem and enrichment on the source type, so one source can be both");
    }

    [Test]
    public async Task ScanAsync_ForAnEnricher_WithholdsTheKeyHeader()
    {
        SourceDescriptor? capturedEnricherSource = null;

        var mockDetector = Substitute.For<IVersionDetector>();
        mockDetector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(new[] { new VersionInfo("1.0.0", null) }, Enumerated: true));
        _registrations.AddDetector(NuGetEcosystem.Key, mockDetector);

        var mockEnricher = Substitute.For<IVersionEnricher>();
        mockEnricher.EnrichVersionAsync(
                Arg.Do<SourceDescriptor>(s => capturedEnricherSource = s),
                Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns((VersionEnrichment?)null);
        _registrations.AddEnricher(ScanSourceType.Changelog, mockEnricher);

        var sources = new[]
        {
            new ConfiguredSource(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/test/repo")
            {
                Credential = AuthCredential.None with { KeyHeader = "X-Api-Key" }
            }
        };

        await _scanner.ScanAsync(new ScanRequest(Guid.NewGuid(), "Test", "nuget", null, sources), CancellationToken.None);

        await Assert.That(capturedEnricherSource).IsNotNull();
        await Assert.That(capturedEnricherSource!.Credential.KeyHeader).IsNull()
            .Because("enrichers reach third-party hosts, so the custom header name stops at the detector");
    }

    [Test]
    public async Task ScanAsync_WithFailingDetector_OtherDetectorsSucceed()
    {
        var mockNuGetDetector = Substitute.For<IVersionDetector>();
        mockNuGetDetector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new VersionDetection(
                new[] { new VersionInfo("1.0.0", new DateTime(2024, 01, 01, 0, 0, 0, DateTimeKind.Utc)) },
                Enumerated: true)));

        var mockNpmDetector = Substitute.For<IVersionDetector>();
        mockNpmDetector.DetectVersionsAsync(Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<VersionDetection>(new Exception("Network error")));

        _registrations.AddDetector(NuGetEcosystem.Key, mockNuGetDetector);
        _registrations.AddDetector(NpmEcosystem.Key, mockNpmDetector);

        var sources = new[]
        {
            new ConfiguredSource(ScanSourceType.NuGet, "TestPackage", Ecosystem: NuGetEcosystem.Key) { Credential = AuthCredential.None },
            new ConfiguredSource(ScanSourceType.Npm, "https://invalid-url.local", Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None }
        };
        var request = new ScanRequest(Guid.NewGuid(), "Test", "mixed", null, sources);

        var result = await _scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Versions).IsNotNull();
        await Assert.That(result.Versions.Count).IsGreaterThan(0);
    }
}
