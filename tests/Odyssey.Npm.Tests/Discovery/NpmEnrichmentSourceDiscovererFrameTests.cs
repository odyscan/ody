using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Discovery.Tests;

/// <summary>
/// What every call reports around the read: its span, the bad-id warning, the metric and the anonymous
/// refusal.
/// </summary>
public sealed class NpmEnrichmentSourceDiscovererFrameTests
{
    private const string RegistryUrl = NpmEcosystem.DefaultRegistryUrl;
    private const string PrivateRegistryUrl = "https://npm.corp.example/";

    private const string PackumentWithRepository = """
        { "name": "lodash", "repository": { "type": "git", "url": "https://github.com/owner/repo" } }
        """;

    private static (NpmEnrichmentSourceDiscoverer Discoverer, FakeHttpMessageHandler Handler) Create(
        CapturingLogger<NpmEnrichmentSourceDiscoverer>? logger = null)
    {
        var handler = new FakeHttpMessageHandler();
        var discoverer = new NpmEnrichmentSourceDiscoverer(
            new HttpClient(handler), logger ?? new CapturingLogger<NpmEnrichmentSourceDiscoverer>());
        return (discoverer, handler);
    }

    [Test]
    public async Task DiscoverAsync_EmitsItsSpanTaggedWithThePackageId()
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NpmTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add,
        };
        ActivitySource.AddActivityListener(listener);
        var (discoverer, handler) = Create();
        handler.AddResponse("frame-span-package", PackumentWithRepository);

        await discoverer.DiscoverAsync("frame-span-package", RegistryUrl, AuthCredential.None, CancellationToken.None);

        var span = activities.Single(activity => activity.GetTagItem("integration.id") as string == "frame-span-package");
        await Assert.That(span.OperationName).IsEqualTo("odyssey.npm.enrich_sources_discover");
    }

    [Test]
    public async Task DiscoverAsync_UnusablePackageId_WarnsOnce()
    {
        var logger = new CapturingLogger<NpmEnrichmentSourceDiscoverer>();
        var (discoverer, _) = Create(logger);

        await discoverer.DiscoverAsync("..", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(logger.Warnings.Single()).IsEqualTo(
            "Skipping the search for npm enrichment sources: '..' has a '.' or '..' part, so it cannot be used safely in a URL path.");
    }

    [Test]
    public async Task DiscoverAsync_HintFound_CountsItUnderNpm()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", PackumentWithRepository);
        using var discovered = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.EnrichmentSourcesDiscovered);

        await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        var measurement = discovered.Single();
        await Assert.That(measurement.Value).IsEqualTo(1);
        await Assert.That(measurement.Tag("ecosystem")).IsEqualTo("npm");
    }

    [Test]
    public async Task DiscoverAsync_NoHint_CountsNothing()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse("lodash", """{ "name": "lodash" }""");
        using var discovered = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.EnrichmentSourcesDiscovered);

        var result = await discoverer.DiscoverAsync("lodash", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(discovered).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_PrivateRegistryReadWithoutACredential_LogsOneDebugLineNamingThePackageAndTheRegistry()
    {
        var logger = new CapturingLogger<NpmEnrichmentSourceDiscoverer>();
        var (discoverer, handler) = Create(logger);
        handler.AddResponse("npm.corp.example/internal-lib", HttpStatusCode.Forbidden, string.Empty);

        await discoverer.DiscoverAsync("internal-lib", PrivateRegistryUrl, AuthCredential.None, CancellationToken.None);

        var debug = logger.Entries.Single(entry => entry.Level == LogLevel.Debug);
        await Assert.That(debug.Message).IsEqualTo(
            "Finding npm enrichment sources for package 'internal-lib' at 'https://npm.corp.example/' needs a credential; skipping it");
        await Assert.That(debug.Exception).IsTypeOf<HttpRequestException>();
    }
}
