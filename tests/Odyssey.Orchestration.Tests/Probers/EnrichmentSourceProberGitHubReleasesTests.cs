using System.Net;
using Odyssey.Abstractions.Scanner;
using RichardSzalay.MockHttp;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberGitHubReleasesTests
{
    [Test]
    public async Task ProbeAsync_GitHubRepositoryUrl_AlwaysReturnsGitHubReleasesSource()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var releases = results.FirstOrDefault(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases).IsNotNull();
        await Assert.That(releases!.Url).IsEqualTo("https://api.github.com/repos/owner/repo/releases");
    }

    [Test]
    public async Task ProbeAsync_GitHubReleasesSource_IsNotVerified()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        var releases = results.First(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.IsVerified).IsFalse();
    }

    [Test]
    public async Task ProbeAsync_GitHubProjectUrlAnyKind_ParsedToReleases()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(
            Hint(new UrlCandidate(GitHubProjectUrl, UrlKind.Project)), CancellationToken.None);

        await Assert.That(results.Any(s => s.Type == ScanSourceType.GitHubReleases)).IsTrue();
    }

    [Test]
    public async Task ProbeAsync_GitHubUrlWithDotGitSuffix_ParsedCorrectly()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo("https://github.com/owner/repo.git")), CancellationToken.None);

        var releases = results.First(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.Url).IsEqualTo("https://api.github.com/repos/owner/repo/releases");
    }

    [Test]
    public async Task ProbeAsync_GitPlusHttpsUrl_ParsedCorrectly()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo("git+https://github.com/owner/repo.git")), CancellationToken.None);

        var releases = results.First(s => s.Type == ScanSourceType.GitHubReleases);
        await Assert.That(releases.Url).IsEqualTo("https://api.github.com/repos/owner/repo/releases");
    }

    [Test]
    public async Task ProbeAsync_SshGitHubUrl_ParsedCorrectly()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(Hint(Repo("git@github.com:owner/repo.git")), CancellationToken.None);

        await Assert.That(results.Any(s => s.Type == ScanSourceType.GitHubReleases)).IsTrue();
    }

    [Test]
    public async Task ProbeAsync_NoGitHubUrl_ReturnsNoGitHubReleasesSource()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.OK);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Page("https://example.com")), CancellationToken.None);

        await Assert.That(results.Any(s => s.Type == ScanSourceType.GitHubReleases)).IsFalse();
    }

    [Test]
    public async Task ProbeAsync_TwoDistinctGitHubRepos_ReturnsReleasesForEach()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(
            Hint(Repo("https://github.com/owner/lib"), new UrlCandidate("https://github.com/owner/docs", UrlKind.Project)),
            CancellationToken.None);

        var releaseUrls = results.Where(s => s.Type == ScanSourceType.GitHubReleases).Select(s => s.Url).ToList();
        await Assert.That(releaseUrls).Contains("https://api.github.com/repos/owner/lib/releases");
        await Assert.That(releaseUrls).Contains("https://api.github.com/repos/owner/docs/releases");
    }

    [Test]
    public async Task ProbeAsync_SameRepoViaTwoCandidates_ReturnsSingleReleasesSource()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(
            Hint(Repo("https://github.com/owner/repo"), new UrlCandidate("https://github.com/owner/repo.git", UrlKind.Project)),
            CancellationToken.None);

        await Assert.That(results.Count(s => s.Type == ScanSourceType.GitHubReleases)).IsEqualTo(1);
    }

    [Test]
    public async Task ProbeAsync_SameRepoDifferingCase_ReturnsSingleReleasesSource()
    {
        var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(
            Hint(Repo("https://github.com/Owner/Repo"), new UrlCandidate("https://github.com/owner/repo", UrlKind.Project)),
            CancellationToken.None);

        await Assert.That(results.Count(s => s.Type == ScanSourceType.GitHubReleases)).IsEqualTo(1);
    }

    [Test]
    public async Task ProbeAsync_MultipleSourcesFound_OrderedByPriority()
    {
        const string externalHomepage = "https://blog.example.com";
        const string externalRssUrl = "https://blog.example.com/feed.xml";
        var html = $"""<html><head><link rel="alternate" type="application/rss+xml" href="{externalRssUrl}"/></head></html>""";

        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md")
            .Respond(HttpStatusCode.OK);
        mock.When(HttpMethod.Get, externalHomepage).Respond("text/html", html);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(
            Hint(Repo(GitHubProjectUrl), Page(externalHomepage)), CancellationToken.None);

        var types = results.Select(s => s.Type).ToList();
        var releasesIdx = types.IndexOf(ScanSourceType.GitHubReleases);
        var changelogIdx = types.IndexOf(ScanSourceType.Changelog);
        var rssIdx = types.IndexOf(ScanSourceType.Rss);

        await Assert.That(releasesIdx).IsLessThan(changelogIdx);
        await Assert.That(changelogIdx).IsLessThan(rssIdx);
    }

    [Test]
    public async Task ProbeAsync_NoCandidates_ReturnsEmptyList()
    {
        var mock = new MockHttpMessageHandler();
        var prober = CreateProber(mock);

        var results = await prober.ProbeAsync(new EnrichmentHint([]), CancellationToken.None);

        await Assert.That(results).IsEmpty();
    }
}
