using System.Text.Json;
using Odyssey.Abstractions.Scanner;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

/// <summary>One release that covers several packages: a package gets the part that names it and its version.</summary>
public sealed class GitHubReleasesEnricherSharedReleaseTests
{
    private const string PageTwoUrl = "releases?page=2&per_page=100";
    private static readonly DateTime OldRelease = new(2025, 01, 10, 0, 0, 0, DateTimeKind.Utc);

    private const string AwsRelease =
        "### 4.1.27.0 (2026-12-18 19:18 UTC)\r\n* Polly (4.1.101.0)\r\n\t* Added new voices.\r\n"
        + "* S3 (4.1.100.2)\r\n\t* Fixed GetPreSignedURL.\r\n\t* Fixed uploads.\r\n* Core 4.1.100.2\r\n\t* Fixed signing.\r\n";

    private const string OpenTelemetryRelease =
        """
        For highlights see the release notes.

        * NuGet: [OpenTelemetry v1.22.0](https://www.nuget.org/packages/OpenTelemetry/1.22.0)

          * **Breaking:** Removed a sampler.

            ```
            * OpenTelemetry.Api v1.22.0
            ```

          See the changelog for details.

        * NuGet: [OpenTelemetry.Api v1.22.0](https://www.nuget.org/packages/OpenTelemetry.Api/1.22.0)

          No notable changes.
        """;

    private const string LambdaRelease =
        """
        ## Release 2026-12-22

        ### Amazon.Lambda.Annotations (2.4.4)
        * Updated YamlDotNet.
        #### Notes
        * Rebuild your templates.
        ### Amazon.Lambda.TestTool (0.19.1)
        * Fixed the port.
        """;

    [Test]
    [Arguments("4.1.27.0", AwsRelease, "AWSSDK.S3", "4.1.100.2", "* Fixed GetPreSignedURL.\n* Fixed uploads.")]
    [Arguments("4.1.27.0", AwsRelease, "AWSSDK.Core", "4.1.100.2", "* Fixed signing.")]
    [Arguments("core-1.22.0", OpenTelemetryRelease, "OpenTelemetry.Api", "1.22.0", "No notable changes.")]
    [Arguments("release_2026-12-22", LambdaRelease, "Amazon.Lambda.Annotations", "2.4.4",
        "* Updated YamlDotNet.\n#### Notes\n* Rebuild your templates.")]
    [Arguments("v19.2.0", "## eslint-plugin-react-hooks@6.1.0\n- New rule", "eslint-plugin-react-hooks", "6.1.0", "- New rule")]
    public async Task EnrichVersionAsync_ReleaseNamesThePackageAndVersion_KeepsOnlyThatPart(
        string tag, string body, string package, string version, string expected)
    {
        var result = await Enrich(package, version, MakeRelease(tag, body));

        await Assert.That(result?.Text).IsEqualTo(expected);
        await Assert.That(result?.Url).IsEqualTo($"https://github.com/owner/repo/releases/tag/{tag}");
        await Assert.That(result?.Scope).IsEqualTo(NotesScope.PackageOnly);
    }

    [Test]
    public async Task EnrichVersionAsync_PartHoldsACodeBlockThatNamesAnotherPackage_IsReadToItsEnd()
    {
        var result = await Enrich("OpenTelemetry", "1.22.0", MakeRelease("core-1.22.0", OpenTelemetryRelease));

        await Assert.That(result?.Text).StartsWith("* **Breaking:** Removed a sampler.");
        await Assert.That(result?.Text).EndsWith("See the changelog for details.");
    }

    [Test]
    public async Task EnrichVersionAsync_AnotherReleaseHasTheVersionAsItsTag_TakesTheOneThatNamesThePackage()
    {
        var result = await Enrich(
            "AWSSDK.S3", "4.1.100.2", MakeRelease("4.1.100.2", "* EC2 (4.1.200.0)\n\t* New types."), MakeRelease("4.1.27.0", AwsRelease));

        await Assert.That(result?.Text).Contains("GetPreSignedURL");
    }

    /// <summary>Its whole text is kept, so a breaking change in it is not hidden.</summary>
    [Test]
    [Arguments("* EC2 (4.1.200.0)\n\t* New types.")]
    [Arguments("* S3 (4.1.100.1)\n\t* An older fix.")]
    [Arguments("- @scope/S3@4.1.100.2\n- S3@4.1.100.2")]
    [Arguments("* S3 4.1.100.2 is now required\n\t* Everywhere.")]
    [Arguments("```\n* S3 (4.1.100.2)\n\t* In a sample.\n```")]
    public async Task EnrichVersionAsync_OwnTagWithoutAPartForThePackage_KeepsTheWholeText(string body)
    {
        var result = await Enrich("AWSSDK.S3", "4.1.100.2", MakeRelease("4.1.100.2", body));

        await Assert.That(result?.Text).IsEqualTo(body);
        await Assert.That(result?.Scope).IsEqualTo(NotesScope.WholeRepository);
    }

    /// <summary>aws-sdk-net 4.0.0.0-preview.12 names S3 (4.0.0.0), weeks before S3 4.0.0 came out.</summary>
    [Test]
    public async Task EnrichVersionAsync_OnlyAPrereleaseNamesTheStableVersion_KeepsTheStableReleaseWhole()
    {
        var result = await Enrich(
            "AWSSDK.S3", "4.0.0",
            MakeRelease("4.0.0.0", "* Core 4.0.0.0\n\t* **Breaking:** Removed it."),
            MakeRelease("4.0.0.0-preview.12", "* S3 (4.0.0.0)\n\t* A preview change.", prerelease: true));

        await Assert.That(result?.Text).Contains("Removed it");
    }

    [Test]
    public async Task EnrichVersionAsync_PrereleaseNamesAPrereleaseVersion_KeepsOnlyThatPart()
    {
        var result = await Enrich("Org.Pkg", "1.0.0-rc.1", MakeRelease("core-1.0.0-rc.1", "Intro\n* Org.Pkg v1.0.0-rc.1\n  * Fixed x.\n* Org.Other v1.0.0-rc.1\n  * Fixed y.", prerelease: true));

        await Assert.That(result?.Text).IsEqualTo("* Fixed x.");
    }

    [Test]
    public async Task EnrichVersionAsync_TagNamesThePackage_KeepsTheWholeText()
    {
        const string body = "Intro\n\n* NuGet: [Org.Pkg v1.0.0](https://www.nuget.org/packages/Org.Pkg/1.0.0)\n\n  * A change";

        var result = await Enrich("Org.Pkg", "1.0.0", MakeRelease("Pkg-1.0.0", body));

        await Assert.That(result?.Text).IsEqualTo(body);
        await Assert.That(result?.Scope).IsEqualTo(NotesScope.Unspecified);
    }

    [Test]
    [Arguments("9.9.0")]
    [Arguments("release_2026-12-22")]
    public async Task EnrichVersionAsync_PartIsOnAnOlderPage_FindsItThereWithoutATagLookup(string newestTag)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(
            Enumerable.Range(0, 100).Select(_ => MakeRelease(newestTag, "* S3 (4.9.0)\n\t* New.", publishedAt: PublishedAt))));
        handler.AddResponse(PageTwoUrl, JsonSerializer.Serialize(new[] { MakeRelease("4.1.27.0", AwsRelease, publishedAt: OldRelease) }));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "AWSSDK.S3"), "4.1.100.2", OldRelease, CancellationToken.None);

        await Assert.That(result?.Text).Contains("GetPreSignedURL");
        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task EnrichVersionAsync_ReleaseLookedUpByItsTagNamesThePackage_KeepsOnlyThatPart()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse("releases/tags/4.1.100.2", JsonSerializer.Serialize(MakeRelease("4.1.100.2", AwsRelease)));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "AWSSDK.S3"), "4.1.100.2", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("* Fixed GetPreSignedURL.\n* Fixed uploads.");
    }

    [Test]
    public async Task EnrichVersionAsync_ReleaseLookedUpByATagThatNamesThePackage_IsNotTheWholeRepositorys()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 100).Select(i => $"pkg@9.{i}.0")]));
        handler.AddResponse("releases/tags/pkg%401.0.0", JsonSerializer.Serialize(MakeRelease("pkg@1.0.0")));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "pkg"), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for pkg@1.0.0");
        await Assert.That(result?.Scope).IsEqualTo(NotesScope.Unspecified);
    }

    /// <summary>Its text outside the part, such as a list of breaking changes beside it, is about the package too.</summary>
    [Test]
    [Arguments("v1.2.0", "## Foo 1.2.0\n- Fixed x\n\n## Breaking changes\n- Removed y")]
    [Arguments("rel/1.2.0", "**Breaking:** needs Node 22.\n\n## Foo 1.2.0\n- Fixed x")]
    public async Task EnrichVersionAsync_OwnTagAndNamesNoOtherPackage_KeepsTheWholeText(string tag, string body)
    {
        var result = await Enrich("Foo", "1.2.0", MakeRelease(tag, body));

        await Assert.That(result?.Text).IsEqualTo(body);
        await Assert.That(result?.Scope).IsEqualTo(NotesScope.WholeRepository);
    }

    [Test]
    public async Task EnrichVersionAsync_SharedReleaseNamesThePackageTwice_KeepsEveryPartUnderItsHeading()
    {
        const string body =
            "## Features\n### Foo 1.2.3\n- Added a\n### Bar 1.2.3\n- Added c\n## Breaking changes\n### Bar 1.2.3\n- Removed d\n### Foo 1.2.3\n- Removed b";

        var result = await Enrich("Foo", "1.2.3", MakeRelease("v1.2.3", body));

        await Assert.That(result?.Text).IsEqualTo("## Features\n- Added a\n\n## Breaking changes\n- Removed b");
    }

    [Test]
    public async Task EnrichVersionAsync_PartNamesThePackageAgainInsideIt_DoesNotRepeatTheText()
    {
        var result = await Enrich("Foo", "1.2.3", MakeRelease("v1.2.3", "* Foo 1.2.3\n  * Foo 1.2.3\n    * Fixed x\n* Bar 1.2.3\n  * Fixed y"));

        await Assert.That(result?.Text).IsEqualTo("* Foo 1.2.3\n  * Fixed x");
    }

    [Test]
    public async Task EnrichVersionAsync_PartOnlySaysWhereToLook_KeepsTheWholeText()
    {
        const string body = "Everything is faster.\n\n* Foo 1.2.0\n\n  See [CHANGELOG](https://github.com/owner/repo/blob/main/CHANGELOG.md) for details.\n* Bar 1.2.0\n  * Fixed y";

        var result = await Enrich("Foo", "1.2.0", MakeRelease("v1.2.0", body));

        await Assert.That(result?.Text).IsEqualTo(body);
        await Assert.That(result?.Scope).IsEqualTo(NotesScope.WholeRepository);
    }

    [Test]
    [Arguments("4.1", "4.1.0")]
    [Arguments("4.1.0.0", "4.1.0")]
    public async Task EnrichVersionAsync_PartSpellsTheVersionWithOtherTrailingZeros_IsFound(string spelled, string version)
    {
        var result = await Enrich("Foo", version, MakeRelease("release_1", $"* Foo {spelled}\n  * Fixed x"));

        await Assert.That(result?.Text).IsEqualTo("* Fixed x");
    }

    /// <summary>The tag on the newer page is another package's, which happens to have the same version number.</summary>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task EnrichVersionAsync_AnotherPackagesTagIsOnANewerPage_StillFindsThePart(int pageOfTheTag)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, PageOfOthers(withTheTag: pageOfTheTag == 1));
        handler.AddResponse(PageTwoUrl, PageOfOthers(withTheTag: pageOfTheTag == 2));
        handler.AddResponse("releases?page=3&per_page=100", JsonSerializer.Serialize(new[] { MakeRelease("4.1.27.0", AwsRelease, publishedAt: OldRelease) }));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "AWSSDK.S3"), "4.1.100.2", OldRelease, CancellationToken.None);

        await Assert.That(result?.Text).Contains("GetPreSignedURL");
    }

    [Test]
    public async Task EnrichVersionAsync_AnotherPackagesTagAndNoPartAnywhere_FallsBackToTheTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, PageOfOthers(withTheTag: true));
        handler.AddResponse(PageTwoUrl, "[]");

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "AWSSDK.S3"), "4.1.100.2", OldRelease, CancellationToken.None);

        await Assert.That(result?.Text).Contains("New types");
    }

    private static string PageOfOthers(bool withTheTag) =>
        JsonSerializer.Serialize(Enumerable.Range(0, 100).Select(i => MakeRelease(
            withTheTag && i == 0 ? "4.1.100.2" : $"9.{i}.0", "* EC2 (4.1.200.0)\n\t* New types.", publishedAt: PublishedAt)));

    private static Task<VersionEnrichment?> Enrich(string package, string version, params object[] releases)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(releases));
        return enricher.EnrichVersionAsync(MakeSource(packageId: package), version, null, CancellationToken.None);
    }
}
