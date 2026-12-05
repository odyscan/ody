using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEcosystemDiscovererTelemetryTests
{
    private static NuGetEcosystemDiscoverer CreateDiscoverer()
    {
        IProjectFileDiscoverer[] discoverers =
        [
            new SdkProjectFileDiscoverer(NullLogger<SdkProjectFileDiscoverer>.Instance),
        ];
        return new NuGetEcosystemDiscoverer(discoverers, NullLogger<NuGetEcosystemDiscoverer>.Instance);
    }

    [Test]
    public async Task DiscoverAsync_EmitsSpan_WithIntegrationCountTag()
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == NuGetTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => activities.Add(a)
        };
        ActivitySource.AddActivityListener(listener);

        var files = new Dictionary<string, string>
        {
            ["src/App.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <PackageReference Include="FluentValidation" Version="12.0.0" />
                  </ItemGroup>
                </Project>
                """
        };
        var provider = new FakeDiscoveryFileProvider(files);

        await CreateDiscoverer().DiscoverAsync([.. files.Keys], provider, CancellationToken.None);

        var span = activities.FirstOrDefault(a =>
            a.OperationName == NuGetTelemetry.DiscoverSpanName &&
            a.GetTagItem("integration.count")?.ToString() == "1");
        await Assert.That(span).IsNotNull();
        await Assert.That(span!.GetTagItem("integration.count")?.ToString()).IsEqualTo("1");
    }
}
