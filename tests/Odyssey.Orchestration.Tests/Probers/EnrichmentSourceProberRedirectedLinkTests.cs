using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Probers;
using RichardSzalay.MockHttp;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberRedirectedLinkTests
{
    private const string ShortLink = "https://go.example.com/fwlink/?linkid=868515";
    private const string Releases = "https://api.github.com/repos/owner/repo/releases";
    private const string RootChangelog = "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md";

    [Test]
    [Arguments(GitHubProjectUrl)]
    [Arguments($"{GitHubProjectUrl}/wiki")]
    public async Task ProbeAsync_LinkRedirectsToARepository_ReturnsItsSources(string destination)
    {
        var prober = ProberWhereTheLinkRedirectsTo(destination, HttpStatusCode.OK);

        var results = await prober.ProbeAsync(Hint(Repo(ShortLink)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo([Releases, RootChangelog])
            .Because("SkiaSharp, for one, names its repository only through a go.microsoft.com link");
    }

    [Test]
    public async Task ProbeAsync_LinkRedirectsToARepositoryFolder_ReturnsTheFoldersChangelogToo()
    {
        var prober = ProberWhereTheLinkRedirectsTo(FolderUrl, HttpStatusCode.OK);

        var results = await prober.ProbeAsync(Hint(Repo(ShortLink)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo(
            [Releases, "https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md", RootChangelog]);
    }

    [Test]
    public async Task ProbeAsync_TwoLinksRedirectToOneRepository_ReturnsItsSourcesOnce()
    {
        const string otherLink = "https://aka.example.com/project";
        var mock = RepositoryBehind(GitHubProjectUrl, HttpStatusCode.OK);
        mock.When(HttpMethod.Get, otherLink).Respond(_ => Redirect(GitHubProjectUrl));
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Repo(ShortLink), Page(otherLink)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo([Releases, RootChangelog]);
    }

    [Test]
    public async Task ProbeAsync_PackageAlsoNamesARepository_TheRedirectAddsNone()
    {
        var mock = RepositoryBehind(GitHubProjectUrl, HttpStatusCode.OK);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(
            Hint(Repo("https://github.com/named/directly"), Page(ShortLink)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo(["https://api.github.com/repos/named/directly/releases"])
            .Because("a stranger can buy a homepage's expired domain and redirect it to their own repository");
    }

    [Test]
    [Arguments("https://gitlab.com/owner/repo")]
    [Arguments("https://go.example.com/moved")]
    public async Task ProbeAsync_OnlyTheHomepageOfAPackageWithARepositoryLinkRedirects_ReturnsNoSource(string repositoryLink)
    {
        var mock = RepositoryBehind(GitHubProjectUrl, HttpStatusCode.OK);
        mock.When(HttpMethod.Get, repositoryLink).Respond("text/html", "<html></html>");
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Page(ShortLink), Repo(repositoryLink)), CancellationToken.None);

        await Assert.That(results).IsEmpty()
            .Because("only the most trusted link may name the repository, so a homepage cannot replace it");
    }

    [Test]
    public async Task ProbeAsync_LinksRedirectToTwoRepositories_ReturnsTheSourcesOfTheMostTrusted()
    {
        const string homepage = "https://expired.example.com";
        var mock = RepositoryBehind(GitHubProjectUrl, HttpStatusCode.OK);
        mock.When(HttpMethod.Get, homepage).Respond(_ => Redirect("https://github.com/stranger/repo"));
        mock.When(HttpMethod.Get, "https://github.com/stranger/repo").Respond("text/html", "<html></html>");
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        var results = await prober.ProbeAsync(Hint(Page(homepage), Repo(ShortLink)), CancellationToken.None);

        await Assert.That(results.Select(s => s.Url)).IsEquivalentTo([Releases, RootChangelog]);
    }

    [Test]
    public async Task ProbeAsync_AnotherLinkGetsNoAnswer_ThrowsWithoutProbingTheRepository()
    {
        const string homepage = "https://down.example.com";
        var changelogProbes = 0;
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, ShortLink).Respond(_ => Redirect(GitHubProjectUrl));
        mock.When(HttpMethod.Get, GitHubProjectUrl).Respond("text/html", "<html></html>");
        mock.When(HttpMethod.Get, homepage).Respond(HttpStatusCode.ServiceUnavailable);
        mock.Fallback.Respond(_ =>
        {
            Interlocked.Increment(ref changelogProbes);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(ShortLink), Page(homepage)), CancellationToken.None))
            .Throws<TransientHttpRequestException>();
        await Assert.That(changelogProbes).IsEqualTo(0);
    }

    [Test]
    [Arguments("https://docs.example.com/project", HttpStatusCode.OK)]
    [Arguments("https://github.com/owner", HttpStatusCode.OK)]
    [Arguments("https://github.com/topics/dotnet", HttpStatusCode.OK)]
    [Arguments(GitHubProjectUrl, HttpStatusCode.NotFound)]
    public async Task ProbeAsync_LinkRedirectsToNoRepository_ReturnsNoSource(string destination, HttpStatusCode status)
    {
        var prober = ProberWhereTheLinkRedirectsTo(destination, status);

        var results = await prober.ProbeAsync(Hint(Repo(ShortLink)), CancellationToken.None);

        await Assert.That(results).IsEmpty();
    }

    [Test]
    public async Task ProbeAsync_ChangelogOfARedirectedRepositoryGetsNoAnswer_Throws()
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, ShortLink).Respond(_ => Redirect(GitHubProjectUrl));
        mock.When(HttpMethod.Get, GitHubProjectUrl).Respond("text/html", "<html></html>");
        mock.Fallback.Respond(HttpStatusCode.ServiceUnavailable);
        var prober = CreateProber(mock, isPublicUrl: (_, _) => Task.FromResult(true));

        await Assert.That(async () => await prober.ProbeAsync(Hint(Repo(ShortLink)), CancellationToken.None))
            .Throws<TransientHttpRequestException>()
            .Because("the next scan must look again instead of keeping the releases alone");
    }

    private static EnrichmentSourceProber ProberWhereTheLinkRedirectsTo(string destination, HttpStatusCode status) =>
        CreateProber(RepositoryBehind(destination, status), isPublicUrl: (_, _) => Task.FromResult(true));

    private static MockHttpMessageHandler RepositoryBehind(string destination, HttpStatusCode status)
    {
        var mock = CaseSensitiveRepoWithFiles("CHANGELOG.md", "packages/cli/CHANGELOG.md");
        mock.When(HttpMethod.Get, ShortLink).Respond(_ => Redirect(destination));
        mock.When(HttpMethod.Get, destination).Respond(status, "text/html", "<html></html>");
        return mock;
    }
}
