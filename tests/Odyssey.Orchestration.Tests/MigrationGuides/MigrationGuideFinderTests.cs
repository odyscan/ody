using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning.MigrationGuides;
using Odyssey.Tests.Common;
using RichardSzalay.MockHttp;

namespace Odyssey.Orchestration.Scanning.Tests.MigrationGuides;

public sealed class MigrationGuideFinderTests
{
    private const string RootTree = "https://api.github.com/repos/owner/repo/git/trees/HEAD";
    private const string DocsTree = "https://api.github.com/repos/owner/repo/git/trees/d0c5?recursive=1";
    private const string PackagesTree = "https://api.github.com/repos/owner/repo/git/trees/d0c5";

    private static string TreeOf(IEnumerable<(string Path, string Type)> entries) =>
        """{"tree":[""" + string.Join(',', entries.Select(e => $$"""{"path":"{{e.Path}}","type":"{{e.Type}}","sha":"d0c5"}""")) + "]}";

    private static Task<MigrationGuideListing?> FindAsync(MockHttpMessageHandler mock, string token = "tok") =>
        new MigrationGuideFinder(new SingleClientHttpClientFactory(new HttpClient(mock)), NullLogger<MigrationGuideFinder>.Instance)
            .FindAsync(
                new GitHubRepo("owner", "repo"),
                token.Length == 0 ? AuthCredential.None : new AuthCredential(token, CredentialScheme.BearerToken),
                CancellationToken.None);

    /// <summary>
    /// A repository holding <paramref name="files"/>, listed only with the token, and refused when
    /// <paramref name="refused"/> names it. Records every request sent.
    /// </summary>
    private static (MockHttpMessageHandler Mock, ConcurrentBag<string> Sent) Repository(string[] refused, params string[] files)
    {
        var underDocs = files.Where(f => f.StartsWith("docs/", StringComparison.Ordinal)).Select(f => (f[5..], "blob")).ToList();
        var packages = files.Where(f => f.StartsWith("packages/", StringComparison.Ordinal)).Select(f => (f[9..], "tree")).ToList();
        var atRoot = files.Where(f => !f.Contains('/')).Select(f => (f, "blob"))
            .Concat(underDocs.Count > 0 ? [("docs", "tree")] : [])
            .Concat(packages.Count > 0 ? [("packages", "tree")] : []);
        var trees = new Dictionary<string, string>
        {
            [RootTree] = TreeOf(atRoot),
            [DocsTree] = TreeOf(underDocs),
            [PackagesTree] = TreeOf(packages),
        };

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

        var listing = await FindAsync(mock);

        await Assert.That(listing!.Guides).IsEquivalentTo(
        [
            new MigrationGuide(16, "https://github.com/owner/repo/blob/HEAD/docs/upgrading/version-16.mdx"),
            new MigrationGuide(null, "https://github.com/owner/repo/blob/HEAD/UPGRADING.md"),
        ]);
        await Assert.That(sent).IsEquivalentTo([RootTree, DocsTree])
            .Because("a large monorepo's whole tree runs to megabytes, and guides sit at the root or under docs");
    }

    [Test]
    [Arguments("docs/a/migrating-to-v5.md", true)]
    [Arguments("docs/intro.md", false)]
    [Arguments("UPGRADING.md", false)]
    [Arguments("docs/migrating-to-v5.md", false)]
    public async Task FindAsync_PackagesFolder_IsListedOnlyWhenAGuideCouldNameAPackage(string doc, bool listed)
    {
        var (mock, sent) = Repository([], doc, "packages/a", "packages/b");

        var listing = await FindAsync(mock);

        await Assert.That(listing!.PackageFolders).IsEquivalentTo(listed ? ["a", "b"] : Array.Empty<string>());
        await Assert.That(sent.Contains(PackagesTree)).IsEqualTo(listed)
            .Because("only a guide has to be told apart from another package's");
    }

    [Test]
    public async Task FindAsync_WithoutAToken_GuessesTheRootNames()
    {
        var (mock, sent) = Repository([], "docs/upgrading/version-16.mdx", "MIGRATION.md");

        var listing = await FindAsync(mock, token: "");

        await Assert.That(listing!.Guides).IsEquivalentTo([new MigrationGuide(null, "https://github.com/owner/repo/blob/HEAD/MIGRATION.md")]);
        await Assert.That(sent).DoesNotContain(RootTree)
            .Because("a listing without a token spends the 60 API requests an hour the release notes need");
    }

    [Test]
    public async Task FindAsync_NoDocsFolder_ListsOnlyTheRootAndEscapesTheUrl()
    {
        var (mock, sent) = Repository([], "README.md", "Upgrade Guide 16.md");

        var listing = await FindAsync(mock);

        await Assert.That(listing!.Guides).IsEquivalentTo([new MigrationGuide(16, "https://github.com/owner/repo/blob/HEAD/Upgrade%20Guide%2016.md")]);
        await Assert.That(sent).IsEquivalentTo([RootTree]);
    }

    [Test]
    [Arguments(RootTree)]
    [Arguments(DocsTree)]
    [Arguments(PackagesTree)]
    public async Task FindAsync_ListingRefused_IsNull(string refused)
    {
        var (mock, _) = Repository([refused], "docs/a/migrating-to-v5.md", "packages/a", "packages/b", "UPGRADING.md");

        var listing = await FindAsync(mock);

        await Assert.That(listing).IsNull().Because("a guide for the major may be in the part that was refused");
    }

    [Test]
    [Arguments(HttpStatusCode.Unauthorized)]
    [Arguments(HttpStatusCode.Forbidden)]
    public async Task FindAsync_TokenRejected_ListsWithoutIt(HttpStatusCode rejection)
    {
        using var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(request => request.Headers.Authorization is null
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(TreeOf([("UPGRADING-16.md", "blob")])) }
            : new HttpResponseMessage(rejection));

        var listing = await FindAsync(mock);

        await Assert.That(listing!.Guides).IsEquivalentTo([new MigrationGuide(16, "https://github.com/owner/repo/blob/HEAD/UPGRADING-16.md")]);
    }

    [Test]
    public async Task FindAsync_RateLimited_IsNullAndSendsNothingWithoutTheToken()
    {
        var sent = 0;
        using var mock = new MockHttpMessageHandler();
        mock.Fallback.Respond(_ =>
        {
            sent++;
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden);
            response.Headers.Add("X-RateLimit-Remaining", "0");
            return response;
        });

        var listing = await FindAsync(mock);

        await Assert.That(listing).IsNull();
        await Assert.That(sent).IsEqualTo(1);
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

        var listing = await FindAsync(mock, token: "");

        await Assert.That(listing).IsNull().Because("a lookup that got no answer must not be kept as finding none");
    }
}
