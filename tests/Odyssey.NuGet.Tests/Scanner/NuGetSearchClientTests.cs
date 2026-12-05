using Odyssey.NuGet.Scanner.Tests.Fakes;
using static Odyssey.NuGet.Scanner.Tests.Fakes.NuGetFeedJson;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed class NuGetSearchClientTests
{
    private static NuGetSearchClient CreateClient(FakeCatalogHttpHandler handler) =>
        new(TestFeed.Over(handler), SearchUrl, details: null);

    private static async Task<IReadOnlyList<NuGetPackageSearchResult>> SearchAsync(params object[] results) =>
        await CreateClient(new FakeCatalogHttpHandler().AddResponse(SearchUrl, SearchResponse(results)))
            .SearchAsync("Pkg", 0, 20, CancellationToken.None);

    [Test]
    public async Task SearchAsync_SendsQueryPaginationAndSemVer2()
    {
        var handler = new FakeCatalogHttpHandler().AddResponse(SearchUrl, SearchResponse());

        await CreateClient(handler).SearchAsync("Fluent Validation", skip: 10, take: 5, CancellationToken.None);

        await Assert.That(handler.RequestLog.Single().Url).IsEqualTo(
            "https://search.example.net/query?q=Fluent%20Validation&skip=10&take=5&prerelease=false&semVerLevel=2.0.0");
    }

    [Test]
    public async Task SearchAsync_SearchUrlWithAQuery_AppendsToIt()
    {
        const string searchUrlWithQuery = "https://search.example.net/query?feed=main";
        var handler = new FakeCatalogHttpHandler().AddResponse(searchUrlWithQuery, SearchResponse());
        var client = new NuGetSearchClient(TestFeed.Over(handler), searchUrlWithQuery, details: null);

        await client.SearchAsync("Pkg", skip: 0, take: 5, CancellationToken.None);

        await Assert.That(handler.RequestLog.Single().Url).IsEqualTo(
            "https://search.example.net/query?feed=main&q=Pkg&skip=0&take=5&prerelease=false&semVerLevel=2.0.0");
    }

    [Test]
    public async Task SearchAsync_MapsEveryField()
    {
        var results = await SearchAsync(new
        {
            id = "FluentValidation",
            version = "11.9.2",
            description = "A validation library.",
            authors = new[] { "Jeremy Skinner" },
            iconUrl = "https://example.com/icon.png",
            projectUrl = "https://fluentvalidation.net/",
            tags = new[] { "validation", "fluent" },
            totalDownloads = 500_000_000L,
        });

        await Assert.That(results.Single()).IsEquivalentTo(new NuGetPackageSearchResult(
            PackageId: "FluentValidation",
            Description: "A validation library.",
            Version: "11.9.2",
            TotalDownloads: 500_000_000L,
            Authors: ["Jeremy Skinner"],
            IconUrl: "https://example.com/icon.png",
            ProjectUrl: "https://fluentvalidation.net/",
            Tags: ["validation", "fluent"]));
    }

    /// <summary>
    /// The protocol lets <c>authors</c> and <c>tags</c> be a string or an array. A string is split the
    /// way the nuspec writes it: authors on commas, tags on spaces.
    /// </summary>
    [Test]
    public async Task SearchAsync_AuthorsAndTagsAsStrings_AreSplit()
    {
        var results = await SearchAsync(new { id = "Pkg", version = "1.0.0", authors = "Alice, Bob", tags = "json  serializer" });

        await Assert.That(results[0].Authors).IsEquivalentTo(["Alice", "Bob"]);
        await Assert.That(results[0].Tags).IsEquivalentTo(["json", "serializer"]);
    }

    [Test]
    public async Task SearchAsync_MissingOptionalFields_MapToEmpty()
    {
        var results = await SearchAsync(new { id = "Pkg", version = "1.0.0" });

        await Assert.That(results[0].TotalDownloads).IsEqualTo(0L);
        await Assert.That(results[0].Authors).IsEmpty();
        await Assert.That(results[0].Tags).IsEmpty();
        await Assert.That(results[0].Description).IsNull();
        await Assert.That(results[0].IconUrl).IsNull();
    }

    [Test]
    public async Task SearchAsync_ReturnsResultsInFeedOrder()
    {
        var results = await SearchAsync(
            new { id = "Pkg.B", version = "2.0.0" },
            new { id = "Pkg.A", version = "1.0.0" });

        await Assert.That(results.Select(r => r.PackageId)).IsEquivalentTo(["Pkg.B", "Pkg.A"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task SearchAsync_NoResults_ReturnsEmptyList()
    {
        await Assert.That(await SearchAsync()).IsEmpty();
    }

    [Test]
    public async Task GetPackageDetailsAsync_WithoutARegistrationResource_ThrowsInvalidOperation()
    {
        var feed = TestFeed.Over(new FakeCatalogHttpHandler());
        var client = new NuGetSearchClient(feed, SearchUrl, details: null);

        await Assert.That(() => client.GetPackageDetailsAsync("Pkg", CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task SearchAsync_SearchNotFound_ReturnsEmptyList()
    {
        var results = await CreateClient(new FakeCatalogHttpHandler()).SearchAsync("Pkg", 0, 20, CancellationToken.None);

        await Assert.That(results).IsEmpty();
    }

    [Test]
    public async Task SearchAsync_ResponseHasNoData_ReturnsEmptyList()
    {
        var results = await CreateClient(new FakeCatalogHttpHandler().AddResponse(SearchUrl, "{}"))
            .SearchAsync("Pkg", 0, 20, CancellationToken.None);

        await Assert.That(results).IsEmpty();
    }

    [Test]
    public async Task SearchAsync_AuthorsAndTagsAreNull_MapToEmpty()
    {
        var results = await SearchAsync(new { id = "Pkg", version = "1.0.0", authors = (object?)null, tags = (object?)null });

        await Assert.That(results[0].Authors).IsEmpty();
        await Assert.That(results[0].Tags).IsEmpty();
    }

    [Test]
    public async Task SearchAsync_TagsIsAnObject_ReadsAsEmptyAndTheRestStillReads()
    {
        var results = await SearchAsync(new { id = "Pkg", version = "1.0.0", tags = new { a = 1 }, projectUrl = "https://pkg.example/" });

        await Assert.That(results[0].Tags).IsEmpty();
        await Assert.That(results[0].ProjectUrl).IsEqualTo("https://pkg.example/").Because("neither a string nor an array: skipped whole, so the properties after it still read");
    }
}
