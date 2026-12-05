using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmEcosystemDiscovererTelemetryTests
{
    private static NpmEcosystemDiscoverer CreateDiscoverer()
    {
        IProjectFileDiscoverer[] discoverers =
        [
            new PackageJsonDiscoverer(NullLogger<PackageJsonDiscoverer>.Instance),
            new PackageLockDiscoverer(NullLogger<PackageLockDiscoverer>.Instance),
        ];
        return new NpmEcosystemDiscoverer(discoverers, NullLogger<NpmEcosystemDiscoverer>.Instance);
    }

    [Test]
    public async Task DiscoverAsync_EmitsSpan_WithIntegrationCountTag()
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == NpmTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => activities.Add(a)
        };
        ActivitySource.AddActivityListener(listener);

        var files = new Dictionary<string, string>
        {
            ["package.json"] = """{ "dependencies": { "react": "18.2.0" } }"""
        };
        var provider = new FakeDiscoveryFileProvider(files);

        await CreateDiscoverer().DiscoverAsync([.. files.Keys], provider, CancellationToken.None);

        var span = activities.FirstOrDefault(a =>
            a.OperationName == NpmTelemetry.DiscoverSpanName &&
            a.GetTagItem("integration.count")?.ToString() == "1");
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("integration.count")?.ToString()).IsEqualTo("1");
    }
}
