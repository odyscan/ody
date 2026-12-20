using System.Text.Json;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

/// <summary>
/// A dated version older than the newest page is looked for on the older pages, which packages sharing the
/// repository share, instead of by a tag lookup each.
/// </summary>
public sealed class GitHubReleasesEnricherPagingTests
{
    private const string PageTwoUrl = "releases?page=2&per_page=100";
    private const string PageThreeUrl = "releases?page=3&per_page=100";
    private static readonly DateTime OldRelease = new(2025, 01, 10, 0, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task EnrichVersionAsync_DatedVersionOnTheSecondPage_FindsItThereWithoutATagLookup()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, NewestFullPage());
        handler.AddResponse(PageTwoUrl, OlderPage(("v1.3.1", OldRelease), ("v1.3.0", OldRelease.AddDays(-1))));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", OldRelease, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for v1.3.1");
        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task EnrichVersionAsync_TwoPackagesOfOneRepository_ReadEachPageOnce()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, NewestFullPage());
        handler.AddResponse(PageTwoUrl, OlderPage(("v1.3.1", OldRelease), ("v1.3.0", OldRelease.AddDays(-1))));

        await enricher.EnrichVersionAsync(
            MakeSource(packageId: "@aws-sdk/client-s3"), "1.3.1", OldRelease, CancellationToken.None);
        var second = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "@aws-sdk/client-sqs"), "1.3.0", OldRelease.AddDays(-1), CancellationToken.None);

        await Assert.That(second?.Text).IsEqualTo("Notes for v1.3.0");
        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task EnrichVersionAsync_PagesEndWithoutTheVersion_StopsWithoutATagLookup()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, NewestFullPage());
        handler.AddResponse(PageTwoUrl, OlderPage(("v1.3.2", OldRelease.AddDays(1)), ("v1.3.0", OldRelease.AddDays(-1))));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", OldRelease, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(2);
    }

    /// <summary>A sibling package can start at an old version number, and its new release sits on a newer page.</summary>
    [Test]
    public async Task EnrichVersionAsync_OnlyASiblingSpellsTheVersionOnAnOlderPage_DoesNotTakeIt()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, NewestFullPage());
        handler.AddResponse(PageTwoUrl, OlderPage(("@scope/devtools@1.3.1", OldRelease.AddDays(300))));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "@scope/core"), "1.3.1", OldRelease, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    /// <summary>GitHub lists releases roughly by date, not strictly, so a page past the version is no proof.</summary>
    [Test]
    public async Task EnrichVersionAsync_APageAlreadyOlderThanTheVersion_StopsThePagesAndLooksTheTagUp()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, NewestFullPage());
        handler.AddResponse(PageTwoUrl, FullPageFrom(OldRelease.AddDays(-60), major: 2));
        handler.AddResponse(PageThreeUrl, OlderPage(("v1.3.1", OldRelease)));
        handler.AddResponse("releases/tags/v1.3.1", JsonSerializer.Serialize(MakeRelease("v1.3.1", body: "From the tag")));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", OldRelease, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("From the tag");
        await Assert.That(handler.SentRequests.Select(r => r.RequestUri!.Query)).DoesNotContain("?page=3&per_page=100");
    }

    /// <summary>A full page of 9.x releases, newest first, a day apart from <see cref="PublishedAt"/> back.</summary>
    private static string NewestFullPage() => FullPageFrom(PublishedAt, major: 9);

    private static string FullPageFrom(DateTime newest, int major) =>
        MakeDatedReleaseListJson([.. Enumerable.Range(0, 100).Select(i => ($"v{major}.{99 - i}.0", newest.AddDays(-i)))]);

    private static string OlderPage(params (string Tag, DateTime PublishedAt)[] releases) =>
        MakeDatedReleaseListJson(releases);
}
