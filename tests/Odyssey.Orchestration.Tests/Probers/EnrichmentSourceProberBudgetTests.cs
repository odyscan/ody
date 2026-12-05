using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Probers;
using RichardSzalay.MockHttp;
using System.Text;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberBudgetTests
{
    [Test]
    public async Task ProbeAsync_GitHubReposExceedBudget_CapsReleasesToMax()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, options: new EnrichmentProberOptions { MaxGitHubRepos = 2, MaxPageProbes = 10 });

        var results = await prober.ProbeAsync(
            Hint(
                Repo("https://github.com/owner/a"),
                new UrlCandidate("https://github.com/owner/b", UrlKind.Project),
                new UrlCandidate("https://github.com/owner/c", UrlKind.Homepage)),
            CancellationToken.None);

        await Assert.That(results.Count(s => s.Type == ScanSourceType.GitHubReleases)).IsEqualTo(2);
    }

    [Test]
    public async Task ProbeAsync_GitHubReposExceedBudget_KeepsMostAuthoritativeKinds()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, options: new EnrichmentProberOptions { MaxGitHubRepos = 1, MaxPageProbes = 10 });

        var results = await prober.ProbeAsync(
            Hint(
                new UrlCandidate("https://github.com/owner/homepage-repo", UrlKind.Homepage),
                Repo("https://github.com/owner/repository-repo")),
            CancellationToken.None);

        var releaseUrls = results.Where(s => s.Type == ScanSourceType.GitHubReleases).Select(s => s.Url).ToList();
        await Assert.That(releaseUrls.Count).IsEqualTo(1);
        await Assert.That(releaseUrls).Contains("https://api.github.com/repos/owner/repository-repo/releases")
            .Because("the Repository kind outranks Homepage, so the repository URL survives the cap of 1");
    }

    [Test]
    public async Task ProbeAsync_PageProbesExceedBudget_CapsPageFetches()
    {
        var getCount = 0;
        HttpResponseMessage CountedHtml()
        {
            Interlocked.Increment(ref getCount);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><head></head></html>", Encoding.UTF8, "text/html"),
            };
        }

        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, "https://a.example.com").Respond(_ => CountedHtml());
        mock.When(HttpMethod.Get, "https://b.example.com").Respond(_ => CountedHtml());
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true),
            options: new EnrichmentProberOptions { MaxGitHubRepos = 10, MaxPageProbes = 1 });

        await prober.ProbeAsync(
            Hint(
                new UrlCandidate("https://a.example.com", UrlKind.Project),
                new UrlCandidate("https://b.example.com", UrlKind.Homepage)),
            CancellationToken.None);

        await Assert.That(getCount).IsEqualTo(1);
    }

    [Test]
    public async Task ProbeAsync_BlankCandidates_DoNotSpendThePageBudget()
    {
        const string homepage = "https://blog.example.com";
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, homepage).Respond(
            "text/html", """<html><head><link rel="alternate" type="application/rss+xml" href="https://blog.example.com/feed.xml"/></head></html>""");
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true),
            options: new EnrichmentProberOptions { MaxPageProbes = 1 });

        var results = await prober.ProbeAsync(Hint(Page(""), Page("  "), Page(homepage)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo(["https://blog.example.com/feed.xml"])
            .Because("registry metadata can carry \"homepage\": \"\", and a blank candidate must not take a slot under the probe cap");
    }
}
