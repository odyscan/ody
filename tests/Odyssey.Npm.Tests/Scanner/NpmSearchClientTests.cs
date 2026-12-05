using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmSearchClientTests
{
    private const string Registry = "https://registry.npmjs.org";

    private static NpmSearchClient CreateClient(HttpMessageHandler handler, NpmScannerOptions? options = null)
    {
        var httpClient = new HttpClient(handler);
        var opts = Options.Create(options ?? new NpmScannerOptions());
        var registryClient = new NpmRegistryClient(
            new HttpClient(new FakeNpmSearchHttpHandler("{}")),
            NullLogger<NpmRegistryClient>.Instance,
            opts);
        return new NpmSearchClient(httpClient, registryClient, NullLogger<NpmSearchClient>.Instance, opts);
    }

    [Test]
    public async Task SearchAsync_WithResults_MapsPackageId()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash", new() { Scope = "unscoped", Version = "4.17.21" })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].PackageId).IsEqualTo("lodash");
    }

    [Test]
    public async Task SearchAsync_WithResults_MapsVersion()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash", new() { Scope = "unscoped", Version = "4.17.21" })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].Version).IsEqualTo("4.17.21");
    }

    [Test]
    public async Task SearchAsync_WithResults_MapsDescription()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash", new() { Description = "Lodash modular utilities." })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].Description).IsEqualTo("Lodash modular utilities.");
    }

    [Test]
    public async Task SearchAsync_WithResults_MapsKeywords()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash", new() { Keywords = ["modules", "stdlib", "util"] })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].Keywords).Contains("modules");
        await Assert.That(results[0].Keywords).Contains("stdlib");
        await Assert.That(results[0].Keywords).Contains("util");
    }

    [Test]
    public async Task SearchAsync_WithResults_MapsAuthor()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash", new() { AuthorName = "John-David Dalton" })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].Author).IsEqualTo("John-David Dalton");
    }

    [Test]
    public async Task SearchAsync_WithResults_MapsLinks()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash",
                new()
                {
                    NpmUrl = "https://www.npmjs.com/package/lodash",
                    HomepageUrl = "https://lodash.com/",
                    RepositoryUrl = "https://github.com/lodash/lodash",
                })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].NpmUrl).IsEqualTo("https://www.npmjs.com/package/lodash");
        await Assert.That(results[0].HomepageUrl).IsEqualTo("https://lodash.com/");
        await Assert.That(results[0].RepositoryUrl).IsEqualTo("https://github.com/lodash/lodash");
    }

    [Test]
    public async Task SearchAsync_WithScopedPackage_MapsScopeCorrectly()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("@angular/core", new() { Scope = "angular" })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "angular", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].Scope).IsEqualTo("angular");
    }

    [Test]
    public async Task SearchAsync_WithUnscopedPackage_ScopeIsNull()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash", new() { Scope = "unscoped" })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].Scope).IsNull();
    }

    [Test]
    public async Task SearchAsync_ConstructsCorrectSearchUrl()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([]));
        var client = CreateClient(handler);

        await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.LastRequestUri).IsNotNull();
        await Assert.That(handler.LastRequestUri!.AbsoluteUri)
            .IsEqualTo("https://registry.npmjs.org/-/v1/search?text=lodash&size=20");
    }

    [Test]
    public async Task SearchAsync_WithEmptyQuery_SendsEmptyText()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([]));
        var client = CreateClient(handler);

        await client.SearchAsync(
            "https://registry.npmjs.org", string.Empty, take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.LastRequestUri!.Query).Contains("text=");
    }

    [Test]
    public async Task SearchAsync_WithQueryContainingSpecialChars_EncodesQuery()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([]));
        var client = CreateClient(handler);

        await client.SearchAsync(
            "https://registry.npmjs.org", "@angular/core", take: 10,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.LastRequestUri!.AbsoluteUri)
            .IsEqualTo("https://registry.npmjs.org/-/v1/search?text=%40angular%2Fcore&size=10");
    }

    [Test]
    public async Task SearchAsync_RespectsCustomRegistryUrl()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([]));
        var client = CreateClient(handler);

        await client.SearchAsync(
            "https://npm.pkg.github.com", "my-pkg", take: 5,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.LastRequestUri!.Host).IsEqualTo("npm.pkg.github.com");
    }

    [Test]
    public async Task SearchAsync_WithNoResults_ReturnsEmptyList()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "nosuchpackage", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results).IsEmpty();
    }

    [Test]
    public async Task SearchAsync_WithMultipleResults_ReturnsAll()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("pkg-a"),
            PackageObject("pkg-b"),
            PackageObject("pkg-c"),
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "pkg", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results.Count).IsEqualTo(3);
    }

    [Test]
    public async Task SearchAsync_WithNullAuthor_AuthorIsNull()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash", new() { AuthorName = null })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].Author).IsNull();
    }

    [Test]
    public async Task SearchAsync_WithNullLinks_LinksAreNull()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([
            PackageObject("lodash", new() { IncludeLinks = false })
        ]));
        var client = CreateClient(handler);

        var results = await client.SearchAsync(
            "https://registry.npmjs.org", "lodash", take: 20,
            AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].NpmUrl).IsNull();
        await Assert.That(results[0].HomepageUrl).IsNull();
        await Assert.That(results[0].RepositoryUrl).IsNull();
    }

    [Test]
    public async Task SearchAsync_WithBearerCredential_SendsIt()
    {
        var handler = new FakeNpmSearchHttpHandler(BuildSearchJson([]));
        var client = CreateClient(handler);

        await client.SearchAsync(
            Registry, "lodash", take: 20,
            new AuthCredential("secret-token", CredentialScheme.BearerToken), CancellationToken.None);

        await Assert.That(handler.LastAuthorization?.ToString()).IsEqualTo("Bearer secret-token");
    }

    [Test]
    public async Task SearchAsync_WithAHitWithoutKeywords_GivesEmptyKeywords()
    {
        var handler = new FakeNpmSearchHttpHandler("""{"objects":[{"package":{"name":"lodash"}}]}""");
        var client = CreateClient(handler);

        var results = await client.SearchAsync(Registry, "lodash", take: 20, AuthCredential.None, CancellationToken.None);

        await Assert.That(results[0].Keywords).IsNotNull();
        await Assert.That(results[0].Keywords).IsEmpty();
    }

    [Test]
    public async Task SearchAsync_OnSuccess_SendsOneRequest()
    {
        var handler = new FakeRateLimitingNpmHandler(HttpStatusCode.TooManyRequests, failCount: 0, BuildSearchJson([]));
        var client = CreateClient(handler, NoDelayRetries(maxRetryAttempts: 3));

        await client.SearchAsync(Registry, "lodash", take: 20, AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.TotalCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task SearchAsync_On429ThenSuccess_RetriesAndReturnsTheResults()
    {
        var handler = new FakeRateLimitingNpmHandler(
            HttpStatusCode.TooManyRequests, failCount: 1, BuildSearchJson([PackageObject("lodash")]));
        var client = CreateClient(handler, NoDelayRetries(maxRetryAttempts: 3));

        var results = await client.SearchAsync(Registry, "lodash", take: 20, AuthCredential.None, CancellationToken.None);

        await Assert.That(results.Select(r => r.PackageId)).IsEquivalentTo(["lodash"]);
        await Assert.That(handler.TotalCallCount).IsEqualTo(2);
    }

    [Test]
    public async Task SearchAsync_On429EveryTime_ThrowsAfterTheLastRetry()
    {
        var handler = new FakeRateLimitingNpmHandler(
            HttpStatusCode.TooManyRequests, failCount: int.MaxValue, BuildSearchJson([]));
        var client = CreateClient(handler, NoDelayRetries(maxRetryAttempts: 2));

        await Assert.That(async () => { await client.SearchAsync(Registry, "lodash", take: 20, AuthCredential.None, CancellationToken.None); })
            .Throws<HttpRequestException>();
        await Assert.That(handler.TotalCallCount).IsEqualTo(3);
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound)]
    [Arguments(HttpStatusCode.Unauthorized)]
    public async Task SearchAsync_OnAStatusThatIsNotRetried_ThrowsWithoutRetrying(HttpStatusCode status)
    {
        var handler = new FakeRateLimitingNpmHandler(status, failCount: int.MaxValue, BuildSearchJson([]));
        var client = CreateClient(handler, NoDelayRetries(maxRetryAttempts: 3));

        await Assert.That(async () => { await client.SearchAsync(Registry, "lodash", take: 20, AuthCredential.None, CancellationToken.None); })
            .Throws<HttpRequestException>();
        await Assert.That(handler.TotalCallCount).IsEqualTo(1);
    }

    private static NpmScannerOptions NoDelayRetries(int maxRetryAttempts) =>
        new() { RetryDelayBaseMs = 0, MaxRetryAttempts = maxRetryAttempts };

    private static string PackageObject(string name, SearchHit? hit = null)
    {
        hit ??= new SearchHit();
        var (scope, version, description, keywords, authorName) =
            (hit.Scope, hit.Version, hit.Description, hit.Keywords, hit.AuthorName);
        var (npmUrl, homepageUrl, repositoryUrl, includeLinks) =
            (hit.NpmUrl, hit.HomepageUrl, hit.RepositoryUrl, hit.IncludeLinks);
        var keywordsJson = keywords is { Length: > 0 }
            ? "[" + string.Join(",", keywords.Select(k => $"\"{k}\"")) + "]"
            : "[]";

        var authorJson = authorName is not null
            ? $"{{\"name\":\"{authorName}\"}}"
            : "null";

        var linksJson = includeLinks
            ? $$"""
              {
                "npm": {{(npmUrl is not null ? $"\"{npmUrl}\"" : "null")}},
                "homepage": {{(homepageUrl is not null ? $"\"{homepageUrl}\"" : "null")}},
                "repository": {{(repositoryUrl is not null ? $"\"{repositoryUrl}\"" : "null")}}
              }
              """
            : "null";

        return $$"""
            {
              "package": {
                "name": "{{name}}",
                "scope": "{{scope}}",
                "version": "{{version}}",
                "description": {{(description is not null ? $"\"{description}\"" : "null")}},
                "keywords": {{keywordsJson}},
                "links": {{linksJson}},
                "author": {{authorJson}}
              }
            }
            """;
    }

    private static string BuildSearchJson(string[] objects) =>
        $$"""{"objects":[{{string.Join(",", objects)}}],"total":{{objects.Length}}}""";

    /// <summary>What a test search hit says besides its name; the defaults are an unscoped 1.0.0 with links.</summary>
    private sealed record SearchHit
    {
        public string Scope { get; init; } = "unscoped";

        public string Version { get; init; } = "1.0.0";

        public string? Description { get; init; }

        public string[]? Keywords { get; init; }

        public string? AuthorName { get; init; } = "Test Author";

        public string? NpmUrl { get; init; }

        public string? HomepageUrl { get; init; }

        public string? RepositoryUrl { get; init; }

        public bool IncludeLinks { get; init; } = true;
    }
}
