using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;
using static Odyssey.NuGet.Discovery.Tests.NuGetEnrichmentSourceDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEnrichmentSourceDiscovererRegistrationTests
{
    private const string GitHubUrl = "https://github.com/owner/repo";

    [Test]
    public async Task ByEcosystem_NuGetEcosystem_ReturnsTrue()
    {
        var (discoverer, _) = Create();
        await Assert.That(new[] { discoverer }.ByEcosystem().ContainsKey("nuget")).IsTrue();
    }

    [Test]
    [Arguments("npm")]
    [Arguments("NuGet")]
    [Arguments("NUGET")]
    public async Task ByEcosystem_VariousEcosystems_ReturnsExpected(string ecosystem)
    {
        var (discoverer, _) = Create();
        await Assert.That(new[] { discoverer }.ByEcosystem().ContainsKey(ecosystem)).IsEqualTo(ecosystem.Equals("NuGet", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task ByEcosystem_NpmEcosystem_ReturnsFalse()
    {
        var (discoverer, _) = Create();
        await Assert.That(new[] { discoverer }.ByEcosystem().ContainsKey("npm")).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_PackageWithProjectUrl_EmitsProjectCandidate()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluent", RegistrationIndexWithProjectUrl(GitHubUrl));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == GitHubUrl && c.Kind == UrlKind.Project)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_RepositoryUrlLivesInCatalogLeaf_EmitsRepositoryCandidate()
    {
        const string leafUrl = "https://api.nuget.org/v3/catalog0/data/2026.01.01.00.00.00/fluentvalidation.1.0.0.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation/index.json", RegistrationIndexWithSummaryLeaf(leafUrl, "https://fluentvalidation.net"));
        handler.AddResponse("catalog0/data", CatalogLeafWithRepository(GitHubUrl, "https://fluentvalidation.net"));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == GitHubUrl && c.Kind == UrlKind.Repository)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_LeafHasRepositoryAndProject_EmitsBothCandidates()
    {
        const string leafUrl = "https://api.nuget.org/v3/catalog0/data/2026.01.01.00.00.00/fluentvalidation.1.0.0.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation/index.json", RegistrationIndexWithSummaryLeaf(leafUrl, "https://fluentvalidation.net"));
        handler.AddResponse("catalog0/data", CatalogLeafWithRepository("https://github.com/owner/repo", "https://fluentvalidation.net"));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == "https://github.com/owner/repo" && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(result.Candidates.Any(c => c.Url == "https://fluentvalidation.net" && c.Kind == UrlKind.Project)).IsTrue();
        await Assert.That(result.Candidates.Any(c => c.Url == DotnetCoreUrl)).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_LeafHasRepositoryButNoProjectUrl_EmitsRepositoryCandidate()
    {
        const string leafUrl = "https://api.nuget.org/v3/catalog0/data/2026.01.01.00.00.00/repoonly.1.0.0.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("repoonly/index.json", RegistrationIndexWithSummaryLeaf(leafUrl));
        handler.AddResponse("catalog0/data", CatalogLeafWithRepository(GitHubUrl));

        var result = await discoverer.DiscoverAsync("RepoOnly", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == GitHubUrl && c.Kind == UrlKind.Repository)).IsTrue();
    }

    [Test]
    [Arguments("\"\"")]
    [Arguments("[]")]
    [Arguments("null")]
    public async Task DiscoverAsync_LeafRepositoryIsNotAnObject_EmitsProjectCandidate(string repositoryJson)
    {
        const string leafUrl = "https://api.nuget.org/v3/catalog0/data/2026.01.01.00.00.00/ardalis.result.10.1.0.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("ardalis.result/index.json", RegistrationIndexWithSummaryLeaf(leafUrl));
        handler.AddResponse("catalog0/data", $$"""{ "repository": {{repositoryJson}}, "projectUrl": "{{GitHubUrl}}" }""");

        var result = await discoverer.DiscoverAsync("Ardalis.Result", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Single()).IsEqualTo(new UrlCandidate(GitHubUrl, UrlKind.Project));
    }

    [Test]
    public async Task DiscoverAsync_NewestLeafDereferencesToNoUrls_FallsBackToAnEarlierLeaf()
    {
        const string leafUrl = "https://api.nuget.org/v3/catalog0/data/2026.01.01.00.00.00/empty.2.0.0.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse(
            "fluentvalidation/index.json",
            RegistrationIndexOlderHasUrlNewerDoesNot("https://fluentvalidation.net", leafUrl));
        handler.AddResponse("catalog0/data", "{}");

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == "https://fluentvalidation.net" && c.Kind == UrlKind.Project)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PackageWithNonGitHubProjectUrl_EmitsCandidateVerbatim()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluent", RegistrationIndexWithProjectUrl("https://fluentvalidation.net"));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == "https://fluentvalidation.net" && c.Kind == UrlKind.Project)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_RegistrationIndexNotFound_ReturnsNull()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_RegistrationIndexHasNoItems_ReturnsNull()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluent", """{ "items": [] }""");

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_CatalogEntryHasNoUrls_ReturnsNull()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluent", """{ "items": [ { "items": [ { "catalogEntry": { } } ] } ] }""");

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_LatestEntryDropsUrlButEarlierHasOne_FallsBackToEarlierEntry()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluent", RegistrationIndexOlderHasUrlNewerDoesNot("https://fluentvalidation.net"));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == "https://fluentvalidation.net" && c.Kind == UrlKind.Project)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PagedRegistrationIndex_DereferencesPageForCandidates()
    {
        const string pageUrl = "https://api.nuget.org/v3/registration5/fluentvalidation/page/0.0.0/9.9.9.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation/index.json", PagedRegistrationIndex(pageUrl));
        handler.AddResponse("/page/", RegistrationPageWithProjectUrl(GitHubUrl));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == GitHubUrl && c.Kind == UrlKind.Project)).IsTrue();
    }

    [Test]
    public async Task DiscoverAsync_PagedRegistrationPageUnreachable_ReturnsNull()
    {
        const string pageUrl = "https://api.nuget.org/v3/registration5/fluentvalidation/page/0.0.0/9.9.9.json";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation/index.json", PagedRegistrationIndex(pageUrl));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task DiscoverAsync_ServiceIndexListsSeveralRegistrationHives_ReadsTheSemVer2Hive()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, """
            {
              "version": "3.0.0",
              "resources": [
                { "@id": "https://api.nuget.org/v3/semver2/", "@type": "RegistrationsBaseUrl/3.6.0" },
                { "@id": "https://api.nuget.org/v3/legacy/", "@type": "RegistrationsBaseUrl" }
              ]
            }
            """);
        handler.AddResponse("semver2/fluentvalidation", RegistrationIndexWithProjectUrl(GitHubUrl));

        await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.SentRequests.Any(r => r.RequestUri!.AbsolutePath.StartsWith("/v3/semver2/"))).IsTrue();
        await Assert.That(handler.SentRequests.Any(r => r.RequestUri!.AbsolutePath.StartsWith("/v3/legacy/"))).IsFalse().Because("the older hives drop SemVer 2.0.0 versions");
    }

    [Test]
    public async Task DiscoverAsync_HintFound_CountsItUnderNuGet()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluent", RegistrationIndexWithProjectUrl(GitHubUrl));
        using var discovered = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.EnrichmentSourcesDiscovered);

        await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        var measurement = discovered.Single();
        await Assert.That(measurement.Value).IsEqualTo(1);
        await Assert.That(measurement.Tag("ecosystem")).IsEqualTo("nuget");
    }
}
