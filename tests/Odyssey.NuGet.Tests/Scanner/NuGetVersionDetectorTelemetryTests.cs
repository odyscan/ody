using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed class NuGetVersionDetectorTelemetryTests
{
    private const string IntegrationName = "Telemetry Test Integration";
    private const string TelemetryTestPackage = "TelemetryTest.UniquePackage";

    private static NuGetVersionDetector CreateDetector(FakeRegistrationClient client) =>
        new(new FakeServiceIndex(client), NullLogger<NuGetVersionDetector>.Instance);

    private static NuGetVersionMetadata MakeVersion(string version) =>
        new(
            Version: version,
            PublishedAt: DateTime.UtcNow,
            IsPrerelease: false,
            IsListed: true,
            IsDeprecated: false,
            DeprecationMessage: null,
            AlternatePackageId: string.Empty,
            LicenseExpression: null,
            TargetFrameworks: [],
            DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>()
        );

    [Test]
    public async Task DetectVersionsAsync_EmitsSpan_WithPackageRegistryAndIntegrationNameTags()
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == NuGetTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => activities.Add(a)
        };
        ActivitySource.AddActivityListener(listener);

        var client = new FakeRegistrationClient([MakeVersion("12.0.0"), MakeVersion("12.1.0")]);
        var detector = CreateDetector(client);
        var source = new SourceDescriptor(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None, PackageId: TelemetryTestPackage);
        var context = new ScanContext(IntegrationName, null);

        await detector.DetectVersionsAsync(source, context, CancellationToken.None);

        var span = activities.FirstOrDefault(a =>
            a.OperationName == NuGetTelemetry.DetectSpanName &&
            a.GetTagItem("package.name")?.ToString() == TelemetryTestPackage);
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("registry.url")?.ToString()).IsEqualTo("https://api.nuget.org/v3/index.json");
        await Assert.That(span.GetTagItem("scan.type")?.ToString()).IsEqualTo("initial");
        await Assert.That(span.GetTagItem("version.count")?.ToString()).IsEqualTo("2");
        await Assert.That(span.GetTagItem("version.detected")).IsNotNull();
        await Assert.That(span.GetTagItem("integration.name")?.ToString()).IsEqualTo(IntegrationName);
    }
}
