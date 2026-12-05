using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherTagMatchingTests
{
    /// <summary>Newtonsoft.Json tags bare, so a lookup that only tried "v" would miss every release.</summary>
    [Test]
    [Arguments("13.0.4", "13.0.4")]
    [Arguments("v1.2.3", "1.2.3")]
    [Arguments("1.2.3", "v1.2.3")]
    [Arguments("v1.2.3", "v1.2.3")]
    public async Task EnrichVersionAsync_TagAndVersionDifferInPrefixOnly_Matches(
        string tagName, string requestedVersion)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(tagName));

        var result = await enricher.EnrichVersionAsync(MakeSource(), requestedVersion, null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.SourceType.Word).IsEqualTo("github-releases");
        await Assert.That(result.Kind).IsEqualTo(EnrichmentKind.PublishedRelease);
        await Assert.That(result.Text).IsEqualTo($"Notes for {tagName}");
        await Assert.That(result.Url).IsEqualTo($"https://github.com/owner/repo/releases/tag/{tagName}");
    }

    [Test]
    [Arguments("pkg@3.0.0", "pkg")]
    [Arguments("Pkg_3.0.0", "Pkg")]
    [Arguments("pkg-3.0.0", "pkg")]
    [Arguments("pkg/3.0.0", "pkg")]
    [Arguments("pkg-v3.0.0", "pkg")]
    [Arguments("pkg@V3.0.0", "pkg")]
    [Arguments("@scope/pkg@3.0.0", "@scope/pkg")]
    [Arguments("pkg@3.0.0", "@scope/pkg")]
    [Arguments("pkg/v3.0.0", "@scope/pkg")]
    [Arguments("sub.pkg-3.0.0", "@scope/sub.pkg")]
    [Arguments("pkg-3.0.0", "@scope/sub.pkg")]
    [Arguments("Sub.Pkg-3.0.0", "Org.Sub.Pkg")]
    [Arguments("PKG-3.0.0", "pkg")]
    public async Task EnrichVersionAsync_TagPrefixNamesThePackage_Matches(string tagName, string packageId)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(tagName, "other-3.0.0"));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: packageId), "3.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo($"Notes for {tagName}")
            .Because("the prefix names the package, or the name's trailing dot-separated segments, ignoring case");
    }

    [Test]
    public async Task EnrichVersionAsync_PrefixedAndBareTagForOneVersion_TakesThePrefixed()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("v5.0.0", "pkg-v5.0.0"));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "pkg"), "5.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for pkg-v5.0.0")
            .Because("in a monorepo the prefix says which package a release belongs to, so it beats a sibling's bare tag");
    }

    [Test]
    public async Task EnrichVersionAsync_ScopedPackageTaggedByItsUnscopedName_BeatsASiblingsBareTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("v1.10.0", "api/v1.10.0"));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "@opentelemetry/api"), "1.10.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for api/v1.10.0")
            .Because("open-telemetry/opentelemetry-js tags @opentelemetry/api as api/v1.10.0 and its SDK as v1.10.0");
    }

    [Test]
    public async Task EnrichVersionAsync_BareTagAndAnotherPackagesPrefix_TakesTheBare()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("other-v5.0.0", "v5.0.0"));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "pkg"), "5.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for v5.0.0");
    }

    [Test]
    [Arguments("core-1.15.1")]
    [Arguments("rel/1.15.1")]
    public async Task EnrichVersionAsync_LoneOtherPrefixSpellingTheVersion_Matches(string tagName)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("coreunstable-1.15.1-beta.1", tagName));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "Org.Api"), "1.15.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo($"Notes for {tagName}")
            .Because("a lone tag spelling the version after another prefix matches, and a tag spelling a prerelease of it does not compete");
    }

    [Test]
    public async Task EnrichVersionAsync_TagEndingInASeparator_IsSkipped()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("pkg-", "1.0.0"));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "pkg"), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for 1.0.0")
            .Because("a tag that ends in a separator has nothing after it to read as a version");
    }

    [Test]
    public async Task EnrichVersionAsync_TwoOtherPrefixesSpellTheVersion_MatchesNeither()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("alpha-1.0.0", "beta-1.0.0"));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "pkg"), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_NoPackageNameAndALonePrefixedSpelling_Matches()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("pkg-2.0.0", "pkg-1.0.0"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for pkg-1.0.0")
            .Because("with no package name only the bare and lone-spelling rules apply, so a lone prefixed spelling still matches");
    }

    [Test]
    [Arguments("x11.0.0")]
    [Arguments("x-11.0.0")]
    [Arguments("pkg1.0.0")]
    [Arguments("release-2024-01")]
    public async Task EnrichVersionAsync_TagThatDoesNotSpellTheVersion_NeverMatches(string tagName)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(tagName));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "pkg"), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull()
            .Because("a version spelled inside a longer number, or with no separator before it, is not this version");
    }

    [Test]
    [Arguments("4.6", "4.6.0")]
    [Arguments("v4.6", "4.6.0")]
    [Arguments("4.0.0.0", "4.0.0")]
    [Arguments("v13", "13.0.0")]
    [Arguments("4.6.0", "4.6")]
    [Arguments("pkg-4.6", "4.6.0")]
    [Arguments("core-4.6", "4.6.0")]
    [Arguments("v2.0-beta.1", "2.0.0-beta.1")]
    public async Task EnrichVersionAsync_TagSpellingTheVersionWithOtherTrailingZeros_Matches(string tagName, string version)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("v9.0.0", tagName));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "pkg"), version, null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo($"Notes for {tagName}")
            .Because("in every rule, versions that differ only in trailing .0 parts are equal");
    }

    [Test]
    [Arguments("2.0", "2.0.0-beta.1")]
    [Arguments("2.0.0-beta.1", "2.0")]
    [Arguments("2.0.0+build.1", "2.0")]
    public async Task EnrichVersionAsync_PrereleaseAgainstItsPaddedStable_DoesNotMatch(string tagName, string version)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(tagName));

        var result = await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    [Arguments("v4.6", "v4.6.0")]
    [Arguments("pkg-4.6", "pkg-4.6.0")]
    [Arguments("alpha-4.6", "beta-4.6.0")]
    public async Task EnrichVersionAsync_ExactAndPaddedTagsInOneRule_TakesTheExact(string padded, string exact)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(padded, exact));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "pkg"), "4.6.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo($"Notes for {exact}");
    }

    [Test]
    public async Task EnrichVersionAsync_PaddedPackagePrefixAndExactBareTag_TakesThePrefixed()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("v4.6.0", "pkg-4.6"));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "pkg"), "4.6.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for pkg-4.6")
            .Because("a padded package-prefixed tag still beats an exact bare one: exact-before-padded applies within each rule");
    }
}
