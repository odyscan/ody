using System.Collections.Concurrent;
using System.Diagnostics;
using NSubstitute;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Npm;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common;
using IVersionDetector = Odyssey.Abstractions.Scanner.IVersionDetector;
using ScanContext = Odyssey.Abstractions.Scanner.ScanContext;
using SourceDescriptor = Odyssey.Abstractions.Scanner.SourceDescriptor;
using VersionDetection = Odyssey.Abstractions.Scanner.VersionDetection;
using VersionInfo = Odyssey.Abstractions.Scanner.VersionInfo;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class IntegrationScannerServiceTelemetryTests
{
    [Test]
    public async Task ScanAsync_EmitsRootSpan_WithIntegrationIdTag()
    {
        var activitiesFromEveryParallelScan = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == OrchestrationTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => activitiesFromEveryParallelScan.Add(a)
        };
        ActivitySource.AddActivityListener(listener);

        var registrations = new FakeScannerRegistrations();
        var integrationId = Guid.NewGuid();
        var sources = new[] { new ConfiguredSource(ScanSourceType.Npm, "https://registry.npmjs.org", PackageId: "lodash", Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None } };

        var scanner = registrations.CreateScanner();
        var request = new ScanRequest(integrationId, "lodash", "npm", null, sources);

        await scanner.ScanAsync(request, CancellationToken.None);

        var span = activitiesFromEveryParallelScan.FirstOrDefault(a =>
            a.OperationName == OrchestrationTelemetry.ScanSpanName &&
            a.GetTagItem("integration.id")?.ToString() == integrationId.ToString());
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("integration.id")?.ToString()).IsEqualTo(integrationId.ToString());

        await Assert.That(span.GetTagItem("ecosystem")?.ToString()).IsEqualTo("npm")
            .Because("the span is one of the two readers of ScanRequest.Ecosystem");
    }

    [Test]
    public async Task ScanAsync_WithAnUntilVersion_TagsTheBoundAndWhatItDropped()
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == OrchestrationTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => activities.Add(a)
        };
        ActivitySource.AddActivityListener(listener);

        var registrations = new FakeScannerRegistrations();
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(
                Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(
                [new VersionInfo("1.0.0", DateTime.UtcNow), new VersionInfo("2.0.0", DateTime.UtcNow)], Enumerated: true));
        registrations.AddDetector(NpmEcosystem.Key, detector);
        var sources = new[] { new ConfiguredSource(ScanSourceType.Npm, "https://registry.npmjs.org", PackageId: "lodash", Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None } };
        var integrationId = Guid.NewGuid();

        await registrations.CreateScanner().ScanAsync(
            new ScanRequest(integrationId, "lodash", "npm", null, sources) { UntilVersion = "1.0.0" }, CancellationToken.None);

        var span = activities.Single(a =>
            a.OperationName == OrchestrationTelemetry.ScanSpanName && a.GetTagItem("integration.id")?.ToString() == integrationId.ToString());
        await Assert.That(span.GetTagItem("until.version")?.ToString()).IsEqualTo("1.0.0");
        await Assert.That(span.GetTagItem("until.dropped.count")).IsEqualTo(1);
    }

    [Test]
    public async Task ScanAsync_TagsDependenciesDiscovered_WithTheRequestsEcosystem()
    {
        var registrations = new FakeScannerRegistrations();
        var detector = Substitute.For<IVersionDetector>();
        detector.DetectVersionsAsync(
                Arg.Any<SourceDescriptor>(), Arg.Any<ScanContext>(), Arg.Any<CancellationToken>())
            .Returns(new VersionDetection(new[] { new VersionInfo("1.1.0", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)) }, Enumerated: true));
        registrations.AddDetector(NpmEcosystem.Key, detector);

        var sources = new[]
        {
            new ConfiguredSource(
                ScanSourceType.Npm, "https://registry.npmjs.org", PackageId: "lodash", Ecosystem: NpmEcosystem.Key) { Credential = AuthCredential.None },
        };

        using var discovered = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.DependenciesDiscovered);

        var scanner = registrations.CreateScanner();
        var request = new ScanRequest(Guid.NewGuid(), "lodash", "npm", null, sources);

        await scanner.ScanAsync(request, CancellationToken.None);

        await Assert.That(discovered.Select(m => m.Tag("ecosystem"))).IsEquivalentTo(["npm"])
            .Because("the metric is the other reader of ScanRequest.Ecosystem, so it can be split by ecosystem");
    }
}
