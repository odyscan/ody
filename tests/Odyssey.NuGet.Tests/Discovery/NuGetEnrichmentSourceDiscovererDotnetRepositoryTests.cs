using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.NuGet.Discovery.Tests.NuGetEnrichmentSourceDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEnrichmentSourceDiscovererDotnetRepositoryTests
{
    [Test]
    public async Task DiscoverAsync_NewerMajorsDeclareTheVmr_UsesTheOlderMajorsRepository()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("microsoft.extensions.logging/index.json", RegistrationIndexWithVersions(FxVersions));
        foreach (var version in FxVersions)
        {
            var repository = version.StartsWith("9.", StringComparison.Ordinal) ? RuntimeUrl : VmrUrl;
            handler.AddResponse($"fx.{version}.json", CatalogLeafWithRepository(repository, DotnetSiteUrl));
        }

        var result = await discoverer.DiscoverAsync(
            "Microsoft.Extensions.Logging", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        var urls = result!.Candidates.Select(c => c.Url).ToList();
        await Assert.That(result.Candidates.Any(c => c.Url == RuntimeUrl && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(urls.IndexOf(RuntimeUrl)).IsLessThan(urls.IndexOf(DotnetCoreUrl));
        await Assert.That(result.Candidates.Any(c => c.Url == VmrUrl)).IsFalse().Because("from 10.0.0 the framework packages name dotnet/dotnet, which tags releases by SDK version; the 9.x leaves still name the product repo");
        var sent = handler.SentRequests.Select(r => r.RequestUri!.AbsoluteUri).ToList();
        await Assert.That(sent).DoesNotContain($"{FxLeafPrefix}10.0.1.json").Because("only one leaf per VMR major is read: 10.0.2");
        await Assert.That(sent).DoesNotContain($"{FxLeafPrefix}10.0.0.json");
    }

    [Test]
    [Arguments("https://github.com/dotnet/runtime")]
    [Arguments("https://github.com/dotnet/aspnetcore")]
    [Arguments("https://github.com/dotnet/efcore")]
    [Arguments("https://github.com/dotnet/winforms")]
    public async Task DiscoverAsync_ProductRepository_AddsDotnetCoreAfterIt(string productRepoUrl)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("productonly/index.json", RegistrationIndexWithVersions("9.0.0"));
        handler.AddResponse(FxLeafPrefix, CatalogLeafWithRepository(productRepoUrl, DotnetSiteUrl));

        var result = await discoverer.DiscoverAsync("ProductOnly", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        var urls = result!.Candidates.Select(c => c.Url).ToList();
        await Assert.That(result.Candidates.Any(c => c.Url == DotnetCoreUrl && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(urls.IndexOf(productRepoUrl)).IsLessThan(urls.IndexOf(DotnetCoreUrl)).Because("dotnet/runtime has no release before 5.0; dotnet/core tags every .NET version since 1.0");
    }

    [Test]
    public async Task DiscoverAsync_EveryVersionDeclaresTheVmr_ReadsDotnetCoreInstead()
    {
        string[] versions = ["10.0.0", "10.0.1", "11.0.0-preview.1"];
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("vmronly/index.json", RegistrationIndexWithVersions(versions));
        handler.AddResponse(FxLeafPrefix, CatalogLeafWithRepository(VmrUrl, DotnetSiteUrl));

        var result = await discoverer.DiscoverAsync("VmrOnly", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == DotnetCoreUrl && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(result.Candidates.Any(c => c.Url == VmrUrl)).IsFalse();
    }

    [Test]
    public async Task DiscoverAsync_MajorMovedToTheVmrMidway_SkipsItsOlderLeaves()
    {
        string[] versions = ["9.0.0", "10.0.0-preview.1", "10.0.0"];
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("midway/index.json", RegistrationIndexWithVersions(versions));
        handler.AddResponse("fx.10.0.0.json", CatalogLeafWithRepository(VmrUrl, DotnetSiteUrl));
        handler.AddResponse(FxLeafPrefix, CatalogLeafWithRepository(RuntimeUrl, DotnetSiteUrl));

        var result = await discoverer.DiscoverAsync("Midway", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == RuntimeUrl && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(handler.SentRequests.Any(r => r.RequestUri!.AbsoluteUri.EndsWith("fx.10.0.0-preview.1.json"))).IsFalse().Because("one read per major keeps the cap for older majors");
    }

    [Test]
    public async Task DiscoverAsync_OlderMajorFailsAfterTheVmr_Throws()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("vmrthenfail/index.json", RegistrationIndexWithVersions("9.0.0", "10.0.0"));
        handler.ThrowFor("fx.9.0.0.json", new HttpRequestException("connection reset"));
        handler.AddResponse(FxLeafPrefix, CatalogLeafWithRepository(VmrUrl, DotnetSiteUrl));

        await Assert.That(async () => await discoverer.DiscoverAsync("VmrThenFail", FeedUrl, AuthCredential.None, CancellationToken.None))
            .Throws<HttpRequestException>().Because("the older major could not be read, so the VMR is not known to be the answer");
    }

    [Test]
    public async Task DiscoverAsync_CapSpentOnVmrMajors_ReadsDotnetCoreInstead()
    {
        string[] versions = ["4.0.0", "5.0.0", "6.0.0", "7.0.0", "8.0.0", "9.0.0", "10.0.0"];
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("vmrmajors/index.json", RegistrationIndexWithVersions(versions));
        handler.AddResponse(FxLeafPrefix, CatalogLeafWithRepository(VmrUrl, DotnetSiteUrl));

        var result = await discoverer.DiscoverAsync("VmrMajors", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == DotnetCoreUrl && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(result.Candidates.Any(c => c.Url == VmrUrl)).IsFalse().Because("past the cap a leaf yields only the summary projectUrl, which says less than the VMR repository");
    }

    [Test]
    public async Task DiscoverAsync_OlderMajorNamesOnlyAProjectUrlAfterTheVmr_ReadsDotnetCoreInstead()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("vmrthenproject/index.json", RegistrationIndexWithVersions("9.0.0", "10.0.0"));
        handler.AddResponse("fx.10.0.0.json", CatalogLeafWithRepository(VmrUrl, DotnetSiteUrl));
        handler.AddResponse(FxLeafPrefix, ProjectUrlOnlyLeaf);

        var result = await discoverer.DiscoverAsync("VmrThenProject", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Any(c => c.Url == DotnetCoreUrl && c.Kind == UrlKind.Repository)).IsTrue();
        await Assert.That(result.Candidates.Any(c => c.Url == VmrUrl)).IsFalse();
    }

    [Test]
    [Arguments("https://github.com/dotnet/corefx")]
    [Arguments("https://github.com/dotnet/coreclr")]
    public async Task DiscoverAsync_PlatformOnlyRepository_IsDroppedAndNothingReplacesIt(string platformRepoUrl)
    {
        var result = await DiscoverPlatformOnlyAsync($"{platformRepoUrl}.git", platformRepoUrl);

        await Assert.That(result).IsNull().Because("corefx and coreclr tag only .NET platform releases: v1.0.0 is .NET Core 1.0.0, not Microsoft.CSharp 1.0.0");
    }

    [Test]
    [Arguments("https://github.com/dotnet/corefx", DotnetSiteUrl, DotnetSiteUrl)]
    [Arguments("https://github.com/DotNet/CoreCLR", DotnetSiteUrl, DotnetSiteUrl)]
    [Arguments("https://github.com/example/lib", "https://github.com/dotnet/corefx", "https://github.com/example/lib")]
    public async Task DiscoverAsync_PlatformOnlyRepository_KeepsTheOtherCandidate(
        string repositoryUrl, string projectUrl, string keptUrl)
    {
        var result = await DiscoverPlatformOnlyAsync(repositoryUrl, projectUrl);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([keptUrl]).Because("the prober reads any github.com URL as a releases source, so a projectUrl naming corefx goes too");
    }

    private static async Task<EnrichmentHint?> DiscoverPlatformOnlyAsync(string repositoryUrl, string projectUrl)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("platformonly/index.json", RegistrationIndexWithVersions("4.7.0"));
        handler.AddResponse(FxLeafPrefix, CatalogLeafWithRepository(repositoryUrl, projectUrl));
        return await discoverer.DiscoverAsync("PlatformOnly", FeedUrl, AuthCredential.None, CancellationToken.None);
    }

    [Test]
    public async Task DiscoverAsync_SeveralMajorsNameTheVmr_TheNewestMajorsHintWins()
    {
        const string newerProjectUrl = "https://newer.example/";
        const string olderProjectUrl = "https://older.example/";
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("package/index.json", RegistrationIndexWithVersions("10.0.0", "11.0.0"));
        handler.AddResponse("fx.11.0.0.json", CatalogLeafWithRepository(VmrUrl, newerProjectUrl));
        handler.AddResponse("fx.10.0.0.json", CatalogLeafWithRepository(VmrUrl, olderProjectUrl));

        var result = await discoverer.DiscoverAsync("Package", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Candidates.Select(c => c.Url)).IsEquivalentTo([DotnetCoreUrl, newerProjectUrl]).Because("the newest VMR major projectUrl is kept, not an older VMR major's");
    }
}
