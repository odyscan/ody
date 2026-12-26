using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Discovery.Services;
using ScannerSource = Odyssey.Abstractions.Scanner.DiscoveredEnrichmentSource;

namespace Odyssey.Orchestration.Discovery.Tests;

public sealed class EnrichmentSourceResolverTests
{
    private const string Ecosystem = "nuget";
    private const string Name = "FluentValidation";
    private const string RegistryUrl = "https://api.nuget.org/v3/index.json";

    [Test]
    public async Task ResolveAsync_KnownSourcesExist_ReturnsThemWithoutDiscoveringOrProbing()
    {
        var known = new FakeKnownProvider
        {
            Known = [new ScannerSource(ScanSourceType.GitHubReleases, "https://github.com/owner/repo/releases", "GitHub Releases", "", true)],
        };
        var discoverer = new FakeDiscoverer { Hint = HintFor("https://github.com/x/y") };
        var prober = new FakeProber();
        var resolver = Create(known, prober, discoverer);

        var result = await resolver.ResolveAsync(Ecosystem, Name, RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).Count().IsEqualTo(1);
        await Assert.That(result[0].Url).IsEqualTo("https://github.com/owner/repo/releases");
        await Assert.That(discoverer.Calls).IsEqualTo(0);
        await Assert.That(prober.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ResolveAsync_NoDiscovererHandlesEcosystem_ReturnsEmpty()
    {
        var prober = new FakeProber();
        var resolver = Create(new FakeKnownProvider(), prober, new FakeDiscoverer { Ecosystem = "npm" });

        var result = await resolver.ResolveAsync(Ecosystem, Name, RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsEmpty();
        await Assert.That(prober.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ResolveAsync_DiscovererReturnsNoHint_ReturnsEmptyWithoutProbing()
    {
        var discoverer = new FakeDiscoverer { Hint = null };
        var prober = new FakeProber();
        var resolver = Create(new FakeKnownProvider(), prober, discoverer);

        var result = await resolver.ResolveAsync(Ecosystem, Name, RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsEmpty();
        await Assert.That(discoverer.Calls).IsEqualTo(1);
        await Assert.That(prober.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ResolveAsync_DiscovererReturnsHint_ProbesWithHintRequestAndReturnsProbedSources()
    {
        var discoverer = new FakeDiscoverer { Hint = HintFor("https://github.com/owner/repo") };
        var prober = new FakeProber
        {
            Result =
            [
                new ScannerSource(ScanSourceType.GitHubReleases, "https://github.com/owner/repo/releases", "GitHub Releases", "", false),
                new ScannerSource(ScanSourceType.Changelog, "https://github.com/owner/repo/blob/main/CHANGELOG.md", "Changelog", "", true),
            ],
        };
        var resolver = Create(new FakeKnownProvider(), prober, discoverer);

        var result = await resolver.ResolveAsync(Ecosystem, Name, RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(prober.Calls).IsEqualTo(1);
        await Assert.That(prober.LastHint!.Candidates[0].Url).IsEqualTo("https://github.com/owner/repo");
        await Assert.That(result).Count().IsEqualTo(2);
        await Assert.That(result.Select(s => s.Type)).Contains(ScanSourceType.Changelog);
    }

    [Test]
    public async Task ResolveAsync_ListedPackage_ProbesOnlyTheListedRepository()
    {
        var discoverer = new FakeDiscoverer { Hint = HintFor("https://github.com/someone/else") };
        var prober = new FakeProber
        {
            Result = [new ScannerSource(ScanSourceType.GitHubReleases, "https://api.github.com/repos/jquery/jquery/releases", "GitHub Releases", "", false)],
        };
        var resolver = Create(new FakeKnownProvider(), prober, discoverer);

        var result = await resolver.ResolveAsync(Ecosystem, "jQuery", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(prober.LastHint!.Candidates).IsEquivalentTo([new UrlCandidate("https://github.com/jquery/jquery", UrlKind.Repository)]);
        await Assert.That(discoverer.Calls).IsEqualTo(0);
        await Assert.That(result).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("https://github.com/highcharts/highcharts-dist", 2)]
    [Arguments(null, 1)]
    public async Task ResolveAsync_PackageWithAListedPage_AddsItToWhatTheMetadataGives(string? repository, int sources)
    {
        var discoverer = new FakeDiscoverer { Ecosystem = "npm", Hint = repository is null ? null : HintFor(repository) };
        var prober = new FakeProber
        {
            Result = [new ScannerSource(ScanSourceType.GitHubReleases, "https://api.github.com/repos/highcharts/highcharts-dist/releases", "GitHub Releases", "", false)],
        };
        var resolver = Create(new FakeKnownProvider(), prober, discoverer);

        var result = await resolver.ResolveAsync("npm", "highcharts", RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).Count().IsEqualTo(sources);
        await Assert.That(result.Single(s => s.Type == ScanSourceType.Changelog).Url).IsEqualTo("https://changelog.highcharts.com/");
    }

    [Test]
    public async Task ResolveAsync_KnownProviderEmpty_FallsThroughToDiscoveryAndProbe()
    {
        var discoverer = new FakeDiscoverer { Hint = HintFor("https://github.com/owner/repo") };
        var prober = new FakeProber
        {
            Result = [new ScannerSource(ScanSourceType.GitHubReleases, "https://github.com/owner/repo/releases", "GitHub Releases", "", false)],
        };
        var known = new FakeKnownProvider { Known = [] };
        var resolver = Create(known, prober, discoverer);

        var result = await resolver.ResolveAsync(Ecosystem, Name, RegistryUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(known.Calls).IsEqualTo(1);
        await Assert.That(discoverer.Calls).IsEqualTo(1);
        await Assert.That(result).Count().IsEqualTo(1);
    }

    [Test]
    public async Task ResolveAsync_PrivateFeed_HandsTheFeedCredentialToTheDiscoverer()
    {
        var credential = new AuthCredential("feed-token", CredentialScheme.BearerToken);
        var discoverer = new FakeDiscoverer { Hint = HintFor("https://github.com/owner/repo") };
        var resolver = Create(new FakeKnownProvider(), new FakeProber(), discoverer);

        await resolver.ResolveAsync(Ecosystem, Name, RegistryUrl, credential, CancellationToken.None);

        await Assert.That(discoverer.LastCredential).IsEqualTo(credential);
    }

    [Test]
    public async Task ResolveAsync_DiscovererFails_PropagatesWithoutProbing()
    {
        var discoverer = new FakeDiscoverer { Failure = new HttpRequestException("feed down") };
        var prober = new FakeProber();
        var resolver = Create(new FakeKnownProvider(), prober, discoverer);

        await Assert.That(async () => await resolver.ResolveAsync(Ecosystem, Name, RegistryUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>()
            .Because("the caller decides what a failure means; turned into an empty list, it would be stored as a real answer");
        await Assert.That(prober.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task ResolveAsync_ProberFails_PropagatesAndTagsTheSpanFailed()
    {
        const string name = "ProberFailsPackage";
        var spans = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == OrchestrationTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Add,
        };
        ActivitySource.AddActivityListener(listener);
        var discoverer = new FakeDiscoverer { Hint = HintFor("https://github.com/owner/repo") };
        var prober = new FakeProber { Failure = new TransientHttpRequestException("probe down") };
        var resolver = Create(new FakeKnownProvider(), prober, discoverer);

        await Assert.That(async () => await resolver.ResolveAsync(Ecosystem, name, RegistryUrl, AuthCredential.None, CancellationToken.None))
            .Throws<TransientHttpRequestException>();
        var span = spans.Single(a => a.GetTagItem(OrchestrationTelemetry.IntegrationNameTag) as string == name);
        await Assert.That(span.GetTagItem(OrchestrationTelemetry.OutcomeTag)).IsEqualTo(OrchestrationTelemetry.OutcomeFailed)
            .Because("a trace must show the probe failed, not just that it ended");
    }

    [Test]
    public async Task ResolveAsync_OnlyAListedPage_CountsItOnTheSpan()
    {
        var spans = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == OrchestrationTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Add,
        };
        ActivitySource.AddActivityListener(listener);
        const string spelledLikeNoOtherTest = "HighCharts";
        var resolver = Create(new FakeKnownProvider(), new FakeProber(), new FakeDiscoverer { Ecosystem = "npm" });

        await resolver.ResolveAsync("npm", spelledLikeNoOtherTest, RegistryUrl, AuthCredential.None, CancellationToken.None);

        var span = spans.Single(a => a.GetTagItem(OrchestrationTelemetry.IntegrationNameTag) as string == spelledLikeNoOtherTest);
        await Assert.That(span.GetTagItem(OrchestrationTelemetry.OutcomeTag)).IsEqualTo("listed");
        await Assert.That(span.GetTagItem(OrchestrationTelemetry.CountTag)).IsEqualTo(1);
    }

    private static EnrichmentSourceResolver Create(
        FakeKnownProvider known,
        FakeProber prober,
        params FakeDiscoverer[] discoverers) =>
        new(discoverers, prober, known, NullLogger<EnrichmentSourceResolver>.Instance);

    private static EnrichmentHint HintFor(string url) =>
        new([new UrlCandidate(url, UrlKind.Repository)]);

    private sealed class FakeKnownProvider : IKnownEnrichmentSourceProvider
    {
        public IReadOnlyList<ScannerSource> Known { get; set; } = [];
        public int Calls { get; private set; }

        public Task<IReadOnlyList<ScannerSource>> GetKnownSourcesAsync(
            string ecosystem, string integrationName, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Known);
        }
    }

    private sealed class FakeDiscoverer : IEnrichmentSourceDiscoverer
    {
        public string Ecosystem { get; init; } = "nuget";
        public EnrichmentHint? Hint { get; set; }
        public Exception? Failure { get; init; }
        public int Calls { get; private set; }
        public AuthCredential? LastCredential { get; private set; }

        public Task<EnrichmentHint?> DiscoverAsync(
            string integrationId, string primarySourceUrl, AuthCredential credential, CancellationToken cancellationToken)
        {
            Calls++;
            LastCredential = credential;
            return Failure is null ? Task.FromResult(Hint) : Task.FromException<EnrichmentHint?>(Failure);
        }
    }

    private sealed class FakeProber : IEnrichmentSourceProber
    {
        public IReadOnlyList<ScannerSource> Result { get; set; } = [];
        public Exception? Failure { get; init; }
        public EnrichmentHint? LastHint { get; private set; }
        public int Calls { get; private set; }

        public Task<IReadOnlyList<ScannerSource>> ProbeAsync(
            EnrichmentHint hint, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastHint = hint;
            return Failure is null ? Task.FromResult(Result) : Task.FromException<IReadOnlyList<ScannerSource>>(Failure);
        }
    }
}
