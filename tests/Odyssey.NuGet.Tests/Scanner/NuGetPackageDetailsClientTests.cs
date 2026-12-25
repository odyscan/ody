using Odyssey.NuGet.Scanner.Tests.Fakes;
using static Odyssey.NuGet.Scanner.Tests.Fakes.NuGetFeedJson;

namespace Odyssey.NuGet.Scanner.Tests;

/// <summary>Package details come from the registration resource: the latest listed version, stable first.</summary>
public sealed class NuGetPackageDetailsClientTests
{
    private static NuGetPackageDetailsClient CreateClient(FakeCatalogHttpHandler handler) =>
        new(new NuGetRegistrationClient(TestFeed.Over(handler), RegistrationsBaseUrl, TestFeed.EmptyCache()));

    private static Task<NuGetPackageDetailsResult?> DetailsAsync(params object[] entries) =>
        CreateClient(new FakeCatalogHttpHandler().AddResponse(RegistrationIndexUrl("Pkg"), InlinedRegistration(entries)))
            .GetPackageDetailsAsync("Pkg", CancellationToken.None);

    [Test]
    public async Task GetPackageDetailsAsync_UnknownPackage_ReturnsNull()
    {
        var result = await CreateClient(new FakeCatalogHttpHandler()).GetPackageDetailsAsync("Pkg", CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_PrefersTheHighestStableVersion()
    {
        var result = await DetailsAsync(Entry("2.0.0-beta"), Entry("1.5.0"), Entry("1.10.0"), Entry("2.0.0-alpha"));

        await Assert.That(result!.Version).IsEqualTo("1.10.0");
    }

    [Test]
    public async Task GetPackageDetailsAsync_AllPrerelease_ReturnsTheHighestPrerelease()
    {
        var result = await DetailsAsync(Entry("2.0.0-alpha"), Entry("2.0.0-beta"));

        await Assert.That(result!.Version).IsEqualTo("2.0.0-beta");
    }

    [Test]
    public async Task GetPackageDetailsAsync_SkipsUnlistedVersions()
    {
        var result = await DetailsAsync(Entry("1.0.0"), Entry("2.0.0", new { listed = false }));

        await Assert.That(result!.Version).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task GetPackageDetailsAsync_OnlyUnlistedVersions_ReturnsNull()
    {
        var result = await DetailsAsync(Entry("1.0.0", new { listed = false }));

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_MapsTheCatalogEntry()
    {
        var result = await DetailsAsync(Entry("1.0.0", new
        {
            id = "FluentValidation",
            description = "A validation library.",
            authors = "Jeremy Skinner, Contributors",
            iconUrl = "https://example.com/icon.png",
            projectUrl = "https://github.com/FluentValidation/FluentValidation",
            licenseExpression = "Apache-2.0",
            tags = new[] { "validation", "fluent" },
            dependencyGroups = new object[]
            {
                new { targetFramework = ".NETCoreApp8.0" },
                new { targetFramework = ".NETStandard2.0" },
                new { },
            },
        }));

        await Assert.That(result).IsEquivalentTo(new NuGetPackageDetailsResult(
            PackageId: "FluentValidation",
            Description: "A validation library.",
            Version: "1.0.0",
            Authors: ["Jeremy Skinner", "Contributors"],
            IconUrl: "https://example.com/icon.png",
            ProjectUrl: "https://github.com/FluentValidation/FluentValidation",
            RepositoryUrl: "https://github.com/FluentValidation/FluentValidation",
            RepositoryType: "git",
            LicenseExpression: "Apache-2.0",
            Tags: ["validation", "fluent"],
            TargetFrameworks: ["net8.0", "netstandard2.0"]));
    }

    [Test]
    [Arguments("https://fluentvalidation.net/")]
    [Arguments(null)]
    public async Task GetPackageDetailsAsync_ProjectUrlNotOnGitHub_HasNoRepository(string? projectUrl)
    {
        var result = await DetailsAsync(Entry("1.0.0", new { projectUrl }));

        await Assert.That(result!.RepositoryUrl).IsNull();
        await Assert.That(result.RepositoryType).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_BlankLicenseExpression_IsNull()
    {
        var result = await DetailsAsync(Entry("1.0.0", new { licenseExpression = "" }));

        await Assert.That(result!.LicenseExpression).IsNull();
    }
}
