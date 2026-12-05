using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;
using static Odyssey.NuGet.Discovery.Tests.NuGetEnrichmentSourceDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

/// <summary>What every call reports around the read: its span, the bad-id warning, the metric and the anonymous refusal.</summary>
public sealed class NuGetEnrichmentSourceDiscovererFrameTests
{
    private const string GitHubUrl = "https://github.com/owner/repo";
    private const string PrivateFeedUrl = "https://nuget.corp.example/v3/index.json";

    [Test]
    public async Task DiscoverAsync_EmitsItsSpanTaggedWithThePackageId()
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NuGetTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add,
        };
        ActivitySource.AddActivityListener(listener);
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("frame.span.package", RegistrationIndexWithProjectUrl(GitHubUrl));

        await discoverer.DiscoverAsync("Frame.Span.Package", FeedUrl, AuthCredential.None, CancellationToken.None);

        var span = activities.Single(activity => activity.GetTagItem("integration.id") as string == "Frame.Span.Package");
        await Assert.That(span.OperationName).IsEqualTo("odyssey.nuget.enrich_sources_discover");
    }

    [Test]
    public async Task DiscoverAsync_UnusablePackageId_WarnsOnceAndSendsNothing()
    {
        var logger = new CapturingLogger<NuGetEnrichmentSourceDiscoverer>();
        var (discoverer, handler) = Create(logger);

        var result = await discoverer.DiscoverAsync("..", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests).IsEmpty();
        await Assert.That(logger.Warnings.Single()).IsEqualTo(
            "Skipping the search for NuGet enrichment sources: '..' has a '.' or '..' part, so it cannot be used safely in a URL path.");
    }

    [Test]
    public async Task DiscoverAsync_NoHint_CountsNothing()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation/index.json", """{ "items": [] }""");
        using var discovered = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.EnrichmentSourcesDiscovered);

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(discovered).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_PrivateFeedReadWithoutACredential_LogsOneDebugLineNamingThePackageAndTheFeed()
    {
        var logger = new CapturingLogger<NuGetEnrichmentSourceDiscoverer>();
        var (discoverer, handler) = Create(logger);
        handler.AddResponse(PrivateFeedUrl, HttpStatusCode.Unauthorized, string.Empty);

        await discoverer.DiscoverAsync("Internal.Lib", PrivateFeedUrl, AuthCredential.None, CancellationToken.None);

        var debug = logger.Entries.Single(entry => entry.Level == LogLevel.Debug);
        await Assert.That(debug.Message).IsEqualTo(
            "Finding NuGet enrichment sources for package 'Internal.Lib' at 'https://nuget.corp.example/v3/index.json' needs a credential; skipping it");
        await Assert.That(debug.Exception).IsTypeOf<HttpRequestException>();
    }
}
