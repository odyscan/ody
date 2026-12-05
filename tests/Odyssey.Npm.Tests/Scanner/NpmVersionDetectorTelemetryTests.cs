using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner.Tests.Fakes;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionDetectorTelemetryTests
{
    private const string Registry = NpmEcosystem.DefaultRegistryUrl;
    private const string TelemetryTestPackage = "telemetry-test-unique-pkg";
    private const string IntegrationName = "Telemetry Test Integration";

    private static NpmVersionDetector CreateDetector(FakeNpmHttpHandler handler) =>
        new(
            new NpmRegistryClient(
                new HttpClient(handler),
                NullLogger<NpmRegistryClient>.Instance,
                Options.Create(new NpmScannerOptions())),
            NullLogger<NpmVersionDetector>.Instance,
            Options.Create(new NpmScannerOptions()));

    [Test]
    public async Task DetectVersionsAsync_EmitsSpan_WithPackageRegistryScanTypeAndIntegrationNameTags()
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == NpmTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => activities.Add(a)
        };
        ActivitySource.AddActivityListener(listener);

        var packumentJson =
            """{"name":"PKGNAME","dist-tags":{"latest":"1.0.0"},"time":{"created":"2020-01-01T00:00:00.000Z","1.0.0":"2021-01-01T00:00:00.000Z"},"versions":{"1.0.0":{"name":"PKGNAME","version":"1.0.0"}}}"""
            .Replace("PKGNAME", TelemetryTestPackage);
        var handler = new FakeNpmHttpHandler().AddResponse(TelemetryTestPackage, packumentJson);
        var detector = CreateDetector(handler);
        var source = new SourceDescriptor(ScanSourceType.Npm, Registry, AuthCredential.None, PackageId: TelemetryTestPackage);
        var context = new ScanContext(IntegrationName, null);

        await detector.DetectVersionsAsync(source, context, CancellationToken.None);

        var span = activities.FirstOrDefault(a =>
            a.OperationName == NpmTelemetry.DetectSpanName &&
            a.GetTagItem("package.name")?.ToString() == TelemetryTestPackage);
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("registry.url")?.ToString()).IsEqualTo(Registry);
        await Assert.That(span.GetTagItem("scan.type")?.ToString()).IsEqualTo("initial");
        await Assert.That(span.GetTagItem("version.count")?.ToString()).IsEqualTo("1");
        await Assert.That(span.GetTagItem("version.detected")?.ToString()).IsEqualTo("1.0.0");
        await Assert.That(span.GetTagItem("integration.name")?.ToString()).IsEqualTo(IntegrationName);
    }
}
