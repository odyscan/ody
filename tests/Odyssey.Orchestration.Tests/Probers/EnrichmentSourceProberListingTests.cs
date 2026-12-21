using System.Collections.Concurrent;
using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Orchestration.Scanning.Probers;
using RichardSzalay.MockHttp;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

public sealed class EnrichmentSourceProberListingTests
{
    private const string RootListing = "https://api.github.com/repos/owner/repo/contents/";
    private const string FolderListing = "https://api.github.com/repos/owner/repo/contents/packages/cli";

    private static string Listing(params string[] files) => Entries(files.Select(f => (f, "file")).Append(("src", "dir")));

    private static string Entries(IEnumerable<(string Name, string Type)> entries) =>
        "[" + string.Join(',', entries.Select(e => $$"""{"name":"{{e.Name}}","type":"{{e.Type}}"}""")) + "]";

    /// <summary>A developer's own scan, the only kind that lists.</summary>
    private static EnrichmentSourceProber Lister(MockHttpMessageHandler mock, string? token = "tok") =>
        CreateProber(mock, tenancy: Tenancy.SingleTenant, gitHubToken: GitHubToken(token));

    /// <summary>A repository that answers each listing, and records every guess at raw.githubusercontent.com.</summary>
    private static (MockHttpMessageHandler Mock, ConcurrentBag<string> Guesses) Listed(params (string Url, string Body)[] listings)
    {
        var mock = new MockHttpMessageHandler();
        foreach (var (url, body) in listings)
            mock.When(HttpMethod.Get, url).WithHeaders("Authorization", "Bearer tok").Respond("application/json", body);

        var guesses = new ConcurrentBag<string>();
        mock.Fallback.Respond(request =>
        {
            if (request.RequestUri!.Host == "raw.githubusercontent.com")
                guesses.Add(request.RequestUri.AbsoluteUri);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        return (mock, guesses);
    }

    private static IEnumerable<string> Changelogs(IReadOnlyList<DiscoveredEnrichmentSource> results) =>
        results.Where(s => s.Type == ScanSourceType.Changelog).Select(s => s.Url);

    [Test]
    public async Task WithToken_ListsTheRoot_AndNamesTheChangelogAsListed()
    {
        var (mock, guesses) = Listed((RootListing, Listing("README.md", "changes.md")));
        var prober = Lister(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(Changelogs(results)).IsEquivalentTo(["https://raw.githubusercontent.com/owner/repo/HEAD/changes.md"]);
        await Assert.That(guesses).IsEmpty()
            .Because("one listing replaces the guessed names, so the number of requests does not grow with them");
    }

    [Test]
    public async Task WithToken_ListsTheFolder_ForAMonorepoPackage()
    {
        var (mock, guesses) = Listed(
            (RootListing, Listing("README.md")),
            (FolderListing, Listing("package.json", "CHANGELOG.md")));
        var prober = Lister(mock);

        var results = await prober.ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(Changelogs(results)).IsEquivalentTo(["https://github.com/owner/repo/blob/HEAD/packages/cli/CHANGELOG.md"]);
        await Assert.That(guesses).IsEmpty();
    }

    [Test]
    public async Task WithToken_NoChangelogListed_FindsNoneWithoutGuessing()
    {
        var (mock, guesses) = Listed((RootListing, Listing("README.md", "LICENSE")));
        var prober = Lister(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(Changelogs(results)).IsEmpty();
        await Assert.That(guesses).IsEmpty();
    }

    [Test]
    [Arguments(HttpStatusCode.Forbidden)]
    [Arguments(HttpStatusCode.Unauthorized)]
    [Arguments(HttpStatusCode.InternalServerError)]
    public async Task WithToken_ListingFails_GuessesTheNames(HttpStatusCode status)
    {
        var mock = new MockHttpMessageHandler();
        mock.When(HttpMethod.Get, RootListing).Respond(status);
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md").Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = Lister(mock);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(Changelogs(results)).IsEquivalentTo(["https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md"])
            .Because("a refused or rate-limited listing says nothing about the files; guessing costs no API quota");
    }

    [Test]
    public async Task WithoutToken_DoesNotList_AndGuessesTheNames()
    {
        var mock = new MockHttpMessageHandler();
        var listed = mock.When(HttpMethod.Get, RootListing).Respond("application/json", Listing("CHANGELOG.md"));
        mock.When(HttpMethod.Head, "https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md").Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = Lister(mock, token: null);

        var results = await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(Changelogs(results)).IsEquivalentTo(["https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md"]);
        await Assert.That(mock.GetMatchCount(listed)).IsEqualTo(0)
            .Because("without a token a listing spends GitHub's 60 requests an hour, which the release notes need");
    }

    [Test]
    public async Task WithToken_ARootChangelogTheEnricherDoesNotTry_IsPassedOnAsItsPage()
    {
        var (mock, _) = Listed((RootListing, Listing("ChangeLog.md")));

        var results = await Lister(mock).ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(Changelogs(results)).IsEquivalentTo(["https://github.com/owner/repo/blob/HEAD/ChangeLog.md"])
            .Because("the enricher reads a raw URL by trying its own spellings, and ChangeLog.md is not one of them");
    }

    [Test]
    public async Task WithToken_AListedSymlink_IsTheChangelog()
    {
        var (mock, _) = Listed((RootListing, Entries([("CHANGELOG.md", "symlink")])));

        var results = await Lister(mock).ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(Changelogs(results)).IsEquivalentTo(["https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md"]);
    }

    [Test]
    public async Task WithToken_AFullListingWithNoChangelog_GuessesTheNames()
    {
        var (mock, guesses) = Listed((RootListing, Entries(Enumerable.Range(0, 1000).Select(i => ($"file{i}.txt", "file")))));

        await Lister(mock).ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(guesses).IsNotEmpty()
            .Because("GitHub lists at most 1000 entries a folder, so the changelog may be past the end");
    }

    [Test]
    public async Task WithToken_AListingThatIsNotAFolder_GuessesTheNames()
    {
        var (mock, guesses) = Listed((RootListing, """{"name":"repo","type":"file"}"""));

        await Lister(mock).ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(guesses).IsNotEmpty();
    }

    [Test]
    public async Task WithToken_AMissingFolder_FindsTheRootChangelogWithoutGuessing()
    {
        var (mock, guesses) = Listed((RootListing, Listing("CHANGELOG.md")));
        mock.When(HttpMethod.Get, FolderListing).Respond(HttpStatusCode.NotFound);

        var results = await Lister(mock).ProbeAsync(Hint(Repo(FolderUrl)), CancellationToken.None);

        await Assert.That(Changelogs(results)).IsEquivalentTo(["https://raw.githubusercontent.com/owner/repo/HEAD/CHANGELOG.md"]);
        await Assert.That(guesses).IsEmpty().Because("a 404 means the folder holds nothing, which a guess would only confirm");
    }

    [Test]
    public async Task WithToken_OnTheSharedPlatform_DoesNotList()
    {
        var mock = new MockHttpMessageHandler();
        var listed = mock.When(HttpMethod.Get, RootListing).Respond("application/json", Listing("CHANGELOG.md"));
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        var prober = CreateProber(mock, tenancy: Tenancy.MultiTenant, gitHubToken: GitHubToken("tok"));

        await prober.ProbeAsync(Hint(Repo(GitHubProjectUrl)), CancellationToken.None);

        await Assert.That(mock.GetMatchCount(listed)).IsEqualTo(0)
            .Because("the ambient token is the developer's own and must not leave their machine's scan");
    }
}
