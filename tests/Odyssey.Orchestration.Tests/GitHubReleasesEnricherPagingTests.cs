using System.Net;
using System.Text.Json;
using Odyssey.Abstractions.Scanner;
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

    /// <summary>A sibling's bare tag on a newer page must not beat the package's own prefixed tag further back.</summary>
    [Test]
    public async Task EnrichVersionAsync_SiblingBareTagBeforeThePackagesOwnTag_TakesTheOwnTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, FullPageFrom(PublishedAt, tag: i => $"pkg-v9.{i}.0"));
        handler.AddResponse(PageTwoUrl, FullPageFrom(OldRelease.AddDays(120), tag: i => i == 0 ? "v1.3.1" : $"other-v8.{i}.0"));
        handler.AddResponse(PageThreeUrl, OlderPage(("pkg-v1.3.1", OldRelease)));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "pkg"), "1.3.1", OldRelease, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for pkg-v1.3.1");
    }

    /// <summary>With a bare tag on page 1 and no prefix to prefer, no older page can change the answer.</summary>
    [Test]
    public async Task EnrichVersionAsync_BareTagOnTheFirstPageAndNoPrefix_ReadsNoOlderPage()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, FullPageFrom(PublishedAt, tag: i => i == 99 ? "v1.3.1" : $"v9.{i}.0"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", OldRelease, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for v1.3.1");
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    [Test]
    public async Task EnrichVersionAsync_TenFullPagesWithoutTheVersion_LooksTheTagUpInsteadOfAnEleventh()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, NewestFullPage());
        for (var page = 2; page <= 10; page++)
            handler.AddResponse($"releases?page={page}&per_page=100", FullPageFrom(PublishedAt.AddDays(-100 * page), major: 20 + page));
        handler.AddResponse("releases/tags/v1.3.1", JsonSerializer.Serialize(MakeRelease("v1.3.1", body: "From the tag")));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", OldRelease.AddYears(-10), CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("From the tag");
        await Assert.That(handler.SentRequests.Select(r => r.RequestUri!.Query)).DoesNotContain("?page=11&per_page=100");
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound, false)]
    [Arguments(HttpStatusCode.ServiceUnavailable, true)]
    public async Task EnrichVersionAsync_SecondPageFails_LooksTheTagUp(HttpStatusCode status, bool mayAnswerLater)
    {
        var gaps = ReadGaps.Track();
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, NewestFullPage());
        handler.AddResponse(PageTwoUrl, status, "");
        handler.AddResponse("releases/tags/v1.3.1", JsonSerializer.Serialize(MakeRelease("v1.3.1", body: "From the tag")));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", OldRelease, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("From the tag");
        await Assert.That(gaps.Any).IsEqualTo(mayAnswerLater);
    }

    [Test]
    public async Task EnrichVersionAsync_UndatedVersion_LooksTheTagUpWithoutReadingPages()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, NewestFullPage());
        handler.AddResponse(PageTwoUrl, OlderPage(("v1.3.1", OldRelease)));
        handler.AddResponse("releases/tags/v1.3.1", JsonSerializer.Serialize(MakeRelease("v1.3.1", body: "From the tag")));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("From the tag");
        await Assert.That(handler.SentRequests.Select(r => r.RequestUri!.Query)).DoesNotContain("?page=2&per_page=100");
    }

    /// <summary>A full page of 9.x releases, newest first, a day apart from <see cref="PublishedAt"/> back.</summary>
    private static string NewestFullPage() => FullPageFrom(PublishedAt, major: 9);

    private static string FullPageFrom(DateTime newest, int major) =>
        FullPageFrom(newest, tag: i => $"v{major}.{99 - i}.0");

    /// <summary>A full page, newest first, a day apart; <paramref name="tag"/> names the release at each position.</summary>
    private static string FullPageFrom(DateTime newest, Func<int, string> tag) =>
        MakeDatedReleaseListJson([.. Enumerable.Range(0, 100).Select(i => (tag(i), newest.AddDays(-i)))]);

    private static string OlderPage(params (string Tag, DateTime PublishedAt)[] releases) =>
        MakeDatedReleaseListJson(releases);
}
