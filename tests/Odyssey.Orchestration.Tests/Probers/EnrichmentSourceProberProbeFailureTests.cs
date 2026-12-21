using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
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

public sealed class EnrichmentSourceProberProbeFailureTests
{
    [Test]
    public async Task ProbeAsync_ChangelogProbeNetworkError_Throws()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Throw(new HttpRequestException("Network error"));
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("a failed probe is an unknown answer, and returning Releases alone would store it as \"found nothing\"");
    }

    [Test]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.ServiceUnavailable)]
    [Arguments(HttpStatusCode.TooManyRequests)]
    public async Task ProbeAsync_ChangelogProbeAnswersRetryableStatus_Throws(HttpStatusCode status)
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(status);
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task ProbeAsync_ANetworkErrorBeforeARateLimit_GivesTheRateLimitAsTheReason()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://raw.githubusercontent.com/*").Throw(new HttpRequestException("network down"));
        mock.When("https://project.test/*").Throw(new HostRateLimitedException("project.test"));
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var thrown = await Assert.That(async () => await prober.ProbeAsync(
                Hint(Repo(GitHubProjectUrl), Page("https://project.test/")), CancellationToken.None))
            .Throws<TransientHttpRequestException>();

        await Assert.That((thrown!.InnerException as HostRateLimitedException)?.Host).IsEqualTo("project.test");
    }

    [Test]
    public async Task ProbeAsync_TwoHostsRateLimit_GivesBoth()
    {
        var mock = new MockHttpMessageHandler();
        mock.When("https://raw.githubusercontent.com/*").Throw(new HostRateLimitedException("raw.githubusercontent.com"));
        mock.When("https://project.test/*").Throw(new HostRateLimitedException("project.test"));
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var thrown = await Assert.That(async () => await prober.ProbeAsync(
                Hint(Repo(GitHubProjectUrl), Page("https://project.test/")), CancellationToken.None))
            .Throws<TransientHttpRequestException>();

        var hosts = (thrown!.InnerException as AggregateException)?.InnerExceptions
            .OfType<HostRateLimitedException>().Select(e => e.Host).Order(StringComparer.Ordinal);
        await Assert.That(hosts).IsEquivalentTo(["project.test", "raw.githubusercontent.com"]);
    }

    [Test]
    public async Task ProbeAsync_ChangelogFoundDespiteAnEarlierFailedFilename_ReturnsIt()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md")
            .Respond(HttpStatusCode.ServiceUnavailable);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG").Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(results.Any(s => s.Type == ScanSourceType.Changelog)).IsTrue();
    }

    [Test]
    public async Task ProbeAsync_UpperCaseFoundWhileLowerCaseTimesOut_ReturnsUpperCase()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md")
            .Respond(HttpStatusCode.OK);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/changelog.md")
            .Throw(new TaskCanceledException("timed out"));
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog?.Url).IsEqualTo("https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProbeAsync_FirstSpellingHitsOrIsRefused_CancelsTheOtherSpellings(bool refused)
    {
        var handler = new FirstSpellingSettles(refused, siblingCount: ChangelogFileNames.Spellings[0].Count - 1);
        var prober = new EnrichmentSourceProber(
            new SingleClientHttpClientFactory(new HttpClient(handler)),
            Options.Create(new EnrichmentProberOptions { TotalTimeoutMs = 60_000, PerProbeTimeoutMs = 60_000 }),
            NullLogger<EnrichmentSourceProber>.Instance,
            new StubAddressGuard((_, _) => Task.FromResult(true)),
            Tenancy.MultiTenant,
            gitHubToken: null);

        await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(handler.SiblingTokens.All(t => t.IsCancellationRequested)).IsTrue()
            .Because("a hit or a refusal settles the name, so the spellings still in flight must not run out the per-probe timeout");
    }

    private sealed class FirstSpellingSettles(bool refused, int siblingCount) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<CancellationToken> _siblingTokens = new();
        private readonly TaskCompletionSource _siblingsSent = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyCollection<CancellationToken> SiblingTokens => _siblingTokens;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            if (uri.Host == "github.com")
                return new HttpResponseMessage(HttpStatusCode.OK);

            if (uri.AbsolutePath.EndsWith("/CHANGELOG.md", StringComparison.Ordinal))
            {
                await _siblingsSent.Task;
                return refused
                    ? throw new PublicAddressBlockedException(uri.Host)
                    : new HttpResponseMessage(HttpStatusCode.OK);
            }

            _siblingTokens.Enqueue(ct);
            if (_siblingTokens.Count == siblingCount)
                _siblingsSent.TrySetResult();

            await Task.Delay(Timeout.Infinite, ct);
            throw new UnreachableException();
        }
    }

    [Test]
    public async Task ProbeAsync_OneSpellingAnswersRetryableStatusAndNoneExists_Throws()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/changelog.md")
            .Respond(HttpStatusCode.ServiceUnavailable);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task ProbeAsync_ChangelogFoundDespiteAnEarlierSpellingFailing_ReturnsIt()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md")
            .Respond(HttpStatusCode.ServiceUnavailable);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/changelog.md")
            .Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var changelog = results.FirstOrDefault(s => s.Type == ScanSourceType.Changelog);
        await Assert.That(changelog?.Url).IsEqualTo("https://raw.githubusercontent.com/owner/repo/HEAD/changelog.md");
    }

    [Test]
    public async Task ProbeAsync_ProbeTimesOut_Throws()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Throw(new TaskCanceledException("timed out"));
        var prober = CreateProber(mock);

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("HttpClient's own timeout surfaces as a TaskCanceledException the caller did not ask for");
    }

    [Test]
    [Arguments("HEAD", GitHubProjectUrl)]
    [Arguments("HEAD", "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md")]
    [Arguments("GET", "https://blog.example.com")]
    public async Task ProbeAsync_RequestOutlastsThePerProbeTimeout_ThrowsBeforeTheTotalBudget(string method, string url)
    {
        var mock = new MockHttpMessageHandler();
        mock.When(new HttpMethod(method), url).Respond(new HangingHandler());
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true),
            options: new EnrichmentProberOptions { TotalTimeoutMs = 20_000, PerProbeTimeoutMs = 50 });
        var clock = Stopwatch.StartNew();

        await Assert.That(async () => await prober.ProbeAsync(
                Hint(Repo(GitHubProjectUrl), Page("https://blog.example.com")), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
        await Assert.That(clock.Elapsed).IsLessThan(TimeSpan.FromSeconds(10))
            .Because("one slow host must not spend the budget every other probe shares");
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new UnreachableException();
        }
    }
}
