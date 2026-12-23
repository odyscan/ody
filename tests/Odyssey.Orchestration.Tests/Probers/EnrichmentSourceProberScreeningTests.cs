using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Enrichers;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Scanning.Probers;
using RichardSzalay.MockHttp;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberScreeningTests
{
    [Test]
    public async Task ProbeAsync_PrivateIpPageUrl_ReturnsEmptyList()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Page("http://192.168.1.1")), CancellationToken.None);

        await Assert.That(results).IsEmpty();
    }

    [Test]
    public async Task ProbeAsync_LoopbackPageUrl_ReturnsEmptyList()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Page("http://127.0.0.1/api")), CancellationToken.None);

        await Assert.That(results).IsEmpty();
    }

    /// <summary>Uses the real guard: ".invalid" never resolves (RFC 6761), so the lookup fails offline.</summary>
    [Test]
    public async Task ProbeAsync_UnresolvableHost_ThrowsAndLogsDebug()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.OK);
        var logger = new CapturingLogger<EnrichmentSourceProber>();
        var prober = CreateProber(mock, logger: logger);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Page("https://ody-nonexistent.invalid/feed")), CancellationToken.None))
            .Throws<TransientHttpRequestException>()
                .Because("the host could resolve next time, so it is an unanswered probe rather than a refusal");
        await Assert.That(logger.Messages(LogLevel.Debug).Any(m => m.Contains("Skipping page probe"))).IsTrue();
    }

    [Test]
    public async Task ProbeAsync_ChangelogProbeRefusedByScreening_DoesNotThrow()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Throw(new PublicAddressBlockedException("raw.githubusercontent.com"));
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(results.Any(s => s.Type == ScanSourceType.GitHubReleases)).IsTrue()
            .Because("a refusal is policy, so a retry would get the same answer");
    }

    [Test]
    public async Task ProbeAsync_ChangelogProbeRefusedByScreening_StopsAfterFirstName()
    {
        var requests = 0;
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, GitHubProjectUrl).Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(_ =>
        {
            Interlocked.Increment(ref requests);
            throw new PublicAddressBlockedException("raw.githubusercontent.com");
        });
        var prober = CreateProber(mock);

        await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(requests).IsLessThanOrEqualTo(ChangelogFileNames.Spellings[0].Count)
            .Because("a blocked host blocks every spelling of every name, so the walk stops instead of logging each one");
    }

    /// <summary>
    /// A host named by a feed is screened to <see cref="ScreeningLevel.PublicOnly"/> everywhere, so a hostile
    /// <c>releaseNotes</c> value cannot reach the address ranges a user allowed.
    /// </summary>
    [Test]
    [Arguments(Tenancy.MultiTenant)]
    [Arguments(Tenancy.SingleTenant)]
    public async Task ProbeAsync_ScreensAPageCandidate_AtTheFeedLevelWhateverTheTenancy(Tenancy tenancy)
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var guard = new StubAddressGuard((_, _) => Task.FromResult(true));
        var prober = new EnrichmentSourceProber(
            new SingleClientHttpClientFactory(mock.ToHttpClient()),
            Options.Create(new EnrichmentProberOptions { TotalTimeoutMs = 5_000, PerProbeTimeoutMs = 4_000 }),
            NullLogger<EnrichmentSourceProber>.Instance,
            guard,
            tenancy,
            gitHubToken: null);

        await prober.ProbeAsync(Hint(Page("https://example.com/blog")), CancellationToken.None);

        await Assert.That(guard.Levels).IsNotEmpty();
        await Assert.That(guard.Levels.All(level => level is ScreeningLevel.PublicOnly)).IsTrue();
    }
}
