using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed partial class NpmSearchClientDetailsTests
{
    private static NpmSearchClient CreateClient(FakeNpmHttpHandler registryHandler)
    {
        var registryClient = new NpmRegistryClient(
            new HttpClient(registryHandler),
            NullLogger<NpmRegistryClient>.Instance,
            Options.Create(new NpmScannerOptions()));

        var searchClient = new HttpClient(new FakeNpmHttpHandler());

        return new NpmSearchClient(
            searchClient,
            registryClient,
            NullLogger<NpmSearchClient>.Instance,
            Options.Create(new NpmScannerOptions()));
    }

    [Test]
    public async Task GetPackageDetailsAsync_PackageNotFound_ReturnsNull()
    {
        var handler = new FakeNpmHttpHandler()
            .AddErrorResponse("lodash", HttpStatusCode.NotFound);
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsPackageId()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new() { LatestVersion = "4.17.21" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.PackageId).IsEqualTo("lodash");
    }

    [Test]
    public async Task GetPackageDetailsAsync_PackumentNameDiffersInCase_ReturnsThePackumentsName()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("Lodash", new() { LatestVersion = "4.17.21" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.PackageId).IsEqualTo("Lodash");
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsVersionFromDistTagsLatest()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new() { LatestVersion = "4.17.21" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Version).IsEqualTo("4.17.21");
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsDescription()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new() { Description = "A modern JS utility library." }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Description).IsEqualTo("A modern JS utility library.");
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsLicense()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new() { License = "MIT" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.License).IsEqualTo("MIT");
    }

    [Test]
    public async Task GetPackageDetailsAsync_PrefersVersionLicenseOverPackumentLicense()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("mylib", BuildPackumentWithVersionOnlyLicense("mylib", "2.0.0", "Apache-2.0"));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "mylib", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.License).IsEqualTo("Apache-2.0");
    }

    [Test]
    public async Task GetPackageDetailsAsync_FallsBackToPackumentLicenseWhenVersionHasNone()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("mylib", BuildPackumentWithPackumentOnlyLicense("mylib", "2.0.0", "MIT"));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "mylib", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.License).IsEqualTo("MIT");
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsKeywords()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new() { Keywords = ["modules", "stdlib"] }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Keywords).Contains("modules");
        await Assert.That(result.Keywords).Contains("stdlib");
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsAuthorFromFirstMaintainer()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new() { MaintainerName = "jdalton" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Author).IsEqualTo("jdalton");
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsHomepageUrl()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new() { Homepage = "https://lodash.com" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.HomepageUrl).IsEqualTo("https://lodash.com");
    }

    [Test]
    public async Task GetPackageDetailsAsync_RepositoryObject_MapsItsType()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new()
            {
                RepositoryUrl = "https://github.com/lodash/lodash",
            }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryType).IsEqualTo("git");
    }

    [Test]
    public async Task GetPackageDetailsAsync_StripsGitPlusPrefixAndDotGitSuffix()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash",
                new() { RepositoryUrl = "git+https://github.com/lodash/lodash.git" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryUrl).IsEqualTo("https://github.com/lodash/lodash");
    }

    [Test]
    public async Task GetPackageDetailsAsync_StripsGitPlusPrefixWithoutDotGit()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash",
                new() { RepositoryUrl = "git+https://github.com/lodash/lodash" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryUrl).IsEqualTo("https://github.com/lodash/lodash");
    }

    [Test]
    public async Task GetPackageDetailsAsync_StripsDotGitSuffixWithoutGitPlus()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash",
                new() { RepositoryUrl = "https://github.com/lodash/lodash.git" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryUrl).IsEqualTo("https://github.com/lodash/lodash");
    }

    [Test]
    public async Task GetPackageDetailsAsync_NormalizesGitSshUrlWithColonSeparator()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash",
                new() { RepositoryUrl = "git+ssh://git@github.com:lodash/lodash.git" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryUrl).IsEqualTo("https://github.com/lodash/lodash");
    }

    [Test]
    public async Task GetPackageDetailsAsync_NormalizesGitSshUrlWithSlashSeparator()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash",
                new() { RepositoryUrl = "git+ssh://git@github.com/lodash/lodash.git" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryUrl).IsEqualTo("https://github.com/lodash/lodash");
    }

    [Test]
    public async Task GetPackageDetailsAsync_NullRepositoryUrl_ReturnsNullRepositoryUrl()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new() { RepositoryUrl = null }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryUrl).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_PublicRegistry_ReturnsNpmUrl()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash"));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.NpmUrl).IsEqualTo("https://www.npmjs.com/package/lodash");
    }

    [Test]
    public async Task GetPackageDetailsAsync_PrivateRegistry_NpmUrlIsNull()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("my-pkg", BuildPackument("my-pkg"));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "my-pkg", "https://npm.pkg.github.com", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.NpmUrl).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_ScopedPackage_ExtractsScope()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("%2F", BuildPackument("@angular/core"));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "@angular/core", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Scope).IsEqualTo("angular");
    }

    [Test]
    public async Task GetPackageDetailsAsync_UnscopedPackage_ScopeIsNull()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash"));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Scope).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsEnginesFromLatestVersion()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackumentWithEngines("lodash", "4.17.21",
                engines: new Dictionary<string, string> { ["node"] = ">=18.0.0" }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Engines).IsNotNull();
        await Assert.That(result.Engines!["node"]).IsEqualTo(">=18.0.0");
    }

    [Test]
    public async Task GetPackageDetailsAsync_NoVersions_EnginesIsNull()
    {
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", BuildPackument("lodash", new()
            {
                LatestVersion = "4.17.21",
                IncludeVersions = false,
            }));
        var client = CreateClient(handler);

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Engines).IsNull();
    }

    private static string BuildPackument(string name, Packument? packument = null)
    {
        packument ??= new Packument();
        var (latestVersion, description, license, homepage) =
            (packument.LatestVersion, packument.Description, packument.License, packument.Homepage);
        var (repositoryUrl, maintainerName, keywords, includeVersions) =
            (packument.RepositoryUrl, packument.MaintainerName, packument.Keywords, packument.IncludeVersions);
        var distTagsJson = latestVersion is not null
            ? "{\"latest\":\"" + latestVersion + "\"}"
            : "{}";

        var keywordsJson = keywords is { Length: > 0 }
            ? "[" + string.Join(",", keywords.Select(k => "\"" + k + "\"")) + "]"
            : "[]";

        var maintainersJson = maintainerName is not null
            ? "[{\"name\":\"" + maintainerName + "\"}]"
            : "[]";

        var repoJson = repositoryUrl is not null
            ? "{\"type\":\"git\",\"url\":\"" + repositoryUrl + "\"}"
            : "null";

        var versionsJson = includeVersions && latestVersion is not null
            ? "{\"" + latestVersion + "\":{\"version\":\"" + latestVersion + "\",\"license\":\"" + license + "\"}}"
            : "{}";

        var descJson = description is not null ? "\"" + description + "\"" : "null";
        var licJson = license is not null ? "\"" + license + "\"" : "null";
        var homeJson = homepage is not null ? "\"" + homepage + "\"" : "null";

        return
            "{" +
            "\"name\":\"" + name + "\"," +
            "\"description\":" + descJson + "," +
            "\"license\":" + licJson + "," +
            "\"homepage\":" + homeJson + "," +
            "\"repository\":" + repoJson + "," +
            "\"keywords\":" + keywordsJson + "," +
            "\"maintainers\":" + maintainersJson + "," +
            "\"dist-tags\":" + distTagsJson + "," +
            "\"versions\":" + versionsJson +
            "}";
    }

    private static string BuildPackumentWithVersionOnlyLicense(string name, string latestVersion, string versionLicense) =>
        "{" +
        "\"name\":\"" + name + "\"," +
        "\"dist-tags\":{\"latest\":\"" + latestVersion + "\"}," +
        "\"versions\":{\"" + latestVersion + "\":{\"version\":\"" + latestVersion + "\",\"license\":\"" + versionLicense + "\"}}" +
        "}";

    private static string BuildPackumentWithPackumentOnlyLicense(string name, string latestVersion, string packumentLicense) =>
        "{" +
        "\"name\":\"" + name + "\"," +
        "\"license\":\"" + packumentLicense + "\"," +
        "\"dist-tags\":{\"latest\":\"" + latestVersion + "\"}," +
        "\"versions\":{\"" + latestVersion + "\":{\"version\":\"" + latestVersion + "\"}}" +
        "}";

    private static string BuildPackumentWithEngines(
        string name,
        string latestVersion,
        Dictionary<string, string> engines)
    {
        var enginesJson = "{" + string.Join(",", engines.Select(e => "\"" + e.Key + "\":\"" + e.Value + "\"")) + "}";
        return
            "{" +
            "\"name\":\"" + name + "\"," +
            "\"license\":\"MIT\"," +
            "\"dist-tags\":{\"latest\":\"" + latestVersion + "\"}," +
            "\"versions\":{\"" + latestVersion + "\":{\"version\":\"" + latestVersion + "\",\"engines\":" + enginesJson + "}}" +
            "}";
    }

    /// <summary>What a test packument says besides its name; the defaults are a plain MIT package at 1.0.0.</summary>
    private sealed record Packument
    {
        public string? LatestVersion { get; init; } = "1.0.0";

        public string? Description { get; init; }

        public string? License { get; init; } = "MIT";

        public string? Homepage { get; init; }

        public string? RepositoryUrl { get; init; }

        public string? MaintainerName { get; init; }

        public string[]? Keywords { get; init; }

        public bool IncludeVersions { get; init; } = true;
    }
}
