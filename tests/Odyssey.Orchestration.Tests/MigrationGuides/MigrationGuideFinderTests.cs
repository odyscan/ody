using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Tests.Common;
using RichardSzalay.MockHttp;
using static Odyssey.Orchestration.Scanning.Tests.Probers.EnrichmentSourceProberSetup;

namespace Odyssey.Orchestration.Scanning.Tests.MigrationGuides;

public sealed class MigrationGuideFinderTests
{
    private const string RootTree = "https://api.github.com/repos/owner/repo/git/trees/HEAD";
    private const string DocsTree = "https://api.github.com/repos/owner/repo/git/trees/d0c5?recursive=1";

    private static string TreeOf(IEnumerable<(string Path, string Type)> entries) =>
        """{"tree":[""" + string.Join(',', entries.Select(e => $$"""{"path":"{{e.Path}}","type":"{{e.Type}}","sha":"d0c5"}""")) + "]}";

    private static MigrationGuideFinder Finder(MockHttpMessageHandler mock, Tenancy tenancy = Tenancy.SingleTenant, string? token = "tok") =>
        new(new SingleClientHttpClientFactory(new HttpClient(mock)), NullLogger<MigrationGuideFinder>.Instance, tenancy, GitHubToken(token));

    /// <summary>
    /// A repository holding <paramref name="files"/>, listed only with the token, and refused when
    /// <paramref name="refused"/> names it. Records every request sent.
    /// </summary>
    private static (MockHttpMessageHandler Mock, ConcurrentBag<string> Sent) Repository(string[] refused, params string[] files)
    {
        var underDocs = files.Where(f => f.StartsWith("docs/", StringComparison.Ordinal)).Select(f => (f[5..], "blob")).ToList();
        var atRoot = files.Where(f => !f.Contains('/')).Select(f => (f, "blob"))
            .Concat(underDocs.Count > 0 ? [("docs", "tree")] : []);
        var trees = new Dictionary<string, string> { [RootTree] = TreeOf(atRoot), [DocsTree] = TreeOf(underDocs) };

        var mock = new MockHttpMessageHandler();
        var sent = new ConcurrentBag<string>();
        mock.Fallback.Respond(request =>
        {
            var url = request.RequestUri!.AbsoluteUri;
            sent.Add(url);
            if (trees.TryGetValue(url, out var tree))
            {
                return !refused.Contains(url) && request.Headers.Authorization?.Parameter == "tok"
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(tree) }
                    : new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            var found = files.Any(f => url == $"https://raw.githubusercontent.com/owner/repo/HEAD/{f}");
            return new HttpResponseMessage(found ? HttpStatusCode.OK : HttpStatusCode.NotFound);
        });
        return (mock, sent);
    }

    [Test]
    public async Task FindAsync_WithToken_ListsTheRootAndItsDocsFolder()
    {
        var (mock, sent) = Repository([], "README.md", "docs/upgrading/version-16.mdx", "UPGRADING.md");

        var guides = await Finder(mock).FindAsync(new GitHubRepo("owner", "repo"), CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo(
        [
            new MigrationGuide(16, "https://github.com/owner/repo/blob/HEAD/docs/upgrading/version-16.mdx"),
            new MigrationGuide(null, "https://github.com/owner/repo/blob/HEAD/UPGRADING.md"),
        ]);
        await Assert.That(sent).IsEquivalentTo([RootTree, DocsTree])
            .Because("a large monorepo's whole tree runs to megabytes, and guides sit at the root or under docs");
    }

    [Test]
    [Arguments(Tenancy.SingleTenant, null)]
    [Arguments(Tenancy.MultiTenant, "tok")]
    public async Task FindAsync_WithoutAListing_GuessesTheRootNames(Tenancy tenancy, string? token)
    {
        var (mock, sent) = Repository([], "docs/upgrading/version-16.mdx", "MIGRATION.md");

        var guides = await Finder(mock, tenancy, token).FindAsync(new GitHubRepo("owner", "repo"), CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(null, "https://github.com/owner/repo/blob/HEAD/MIGRATION.md")]);
        await Assert.That(sent).DoesNotContain(RootTree)
            .Because("a listing without a token spends the 60 API requests an hour the release notes need");
    }

    [Test]
    public async Task FindAsync_NoDocsFolder_ListsOnlyTheRootAndEscapesTheUrl()
    {
        var (mock, sent) = Repository([], "README.md", "Upgrade Guide 16.md");

        var guides = await Finder(mock).FindAsync(new GitHubRepo("owner", "repo"), CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(16, "https://github.com/owner/repo/blob/HEAD/Upgrade%20Guide%2016.md")]);
        await Assert.That(sent).IsEquivalentTo([RootTree]);
    }

    [Test]
    [Arguments(RootTree)]
    [Arguments(DocsTree)]
    public async Task FindAsync_ListingRefused_GuessesTheRootNames(string refused)
    {
        var (mock, _) = Repository([refused], "docs/upgrading/version-16.mdx", "UPGRADING.md");

        var guides = await Finder(mock).FindAsync(new GitHubRepo("owner", "repo"), CancellationToken.None);

        await Assert.That(guides).IsEquivalentTo([new MigrationGuide(null, "https://github.com/owner/repo/blob/HEAD/UPGRADING.md")]);
    }

    [Test]
    [Arguments("reset")]
    [Arguments("timeout")]
    [Arguments("503")]
    public async Task FindAsync_NoAnswer_IsNull(string failure)
    {
        var mock = new MockHttpMessageHandler();
        switch (failure)
        {
            case "reset":
                mock.Fallback.Throw(new HttpRequestException("connection reset"));
                break;
            case "timeout":
                mock.Fallback.Throw(new TaskCanceledException("the client's timeout passed"));
                break;
            default:
                mock.Fallback.Respond(HttpStatusCode.ServiceUnavailable);
                break;
        }

        var guides = await Finder(mock, token: null).FindAsync(new GitHubRepo("owner", "repo"), CancellationToken.None);

        await Assert.That(guides).IsNull().Because("a lookup that got no answer must not be kept as finding none");
    }
}
