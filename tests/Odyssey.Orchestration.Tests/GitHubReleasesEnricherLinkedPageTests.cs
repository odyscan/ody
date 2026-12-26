using System.Net;
using System.Text.Json;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherLinkedPageTests
{
    private const string Post = "https://example.com/announcing-pkg-5-8/";
    private const string Body = $"For release notes, check out the [release announcement]({Post}).";
    private const string Article = "<!doctype html><article><h1>Announcing Pkg 5.8</h1><p>All new.</p></article>";

    private static readonly DateTime Day = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private static object Release(string tag, int day, string? body = Body, bool prerelease = false) =>
        new
        {
            tag_name = tag,
            body,
            prerelease,
            draft = false,
            published_at = Day.AddDays(day),
            html_url = $"https://github.com/owner/repo/releases/tag/{tag}",
        };

    private static void Lists(FakeHttpMessageHandler handler, params object[] releases) =>
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(releases));

    [Test]
    public async Task EnrichVersionAsync_LinkOnlyRelease_GivesTheLinkedArticle()
    {
        var (enricher, handler) = CreateEnricher();
        Lists(handler, Release("v5.8.3", 30), Release("v5.8.2", 1), Release("v5.8.1-rc", 0, prerelease: true), Release("v5.7.0", -1, body: null));
        handler.AddResponse(Post, Article);

        var result = await enricher.EnrichVersionAsync(
            MakeSource(credential: new AuthCredential("secret", CredentialScheme.BearerToken)), "5.8.2", null, CancellationToken.None);

        var article = new VersionEnrichment(ScanSourceType.GitHubReleases, "# Announcing Pkg 5.8\n\nAll new.", Post, EnrichmentKind.PublishedRelease)
        {
            Scope = NotesScope.WholeRepository,
        };
        await Assert.That(result).IsEqualTo(article);
        await Assert.That(handler.SentRequests.Single(r => r.RequestUri!.Host == "example.com").Headers.Authorization).IsNull();
    }

    [Test]
    [Arguments(1)]
    [Arguments(60)]
    public async Task EnrichVersionAsync_LaterReleaseOfTheSameArticle_KeepsItsOwnText(int firstPublishedOn)
    {
        var (enricher, handler) = CreateEnricher();
        Lists(handler, Release("v5.8.3", 30), Release("v5.8.2", firstPublishedOn, Body.Replace("5-8/", "5-8", StringComparison.Ordinal)));
        handler.AddResponse("example.com/announcing-pkg-5-8", Article);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "5.8.3", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo(Body).Because("5.8.2 to 5.8.3 must not list what changed in 5.8");
    }

    [Test]
    public async Task EnrichVersionAsync_SiblingPackageOfTheSameArticle_StillGetsIt()
    {
        var (enricher, handler) = CreateEnricher();
        Lists(handler, Release("cli@5.8.0", 2), Release("core@5.8.0", 1));
        handler.AddResponse(Post, Article);

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "cli"), "5.8.0", null, CancellationToken.None);

        await Assert.That(result?.Url).IsEqualTo(Post);
    }

    [Test]
    [Arguments("v5.8.2", "For release notes")]
    [Arguments("v5.7.0", "All new.")]
    public async Task EnrichVersionAsync_FirstReleaseMayBeOnAnOlderPage_LooksThere(string tagOnNextPage, string expected)
    {
        var (enricher, handler) = CreateEnricher();
        var newer = Enumerable.Range(0, 99).Select(i => Release($"v9.{i}.0", 200 - i, "Own notes"));
        Lists(handler, [.. newer, Release("v5.8.3", 30)]);
        handler.AddResponse("releases?page=2", JsonSerializer.Serialize(
            Enumerable.Range(0, 100).Select(i => Release($"v8.{i}.0", 29, "Own notes")).ToArray()));
        handler.AddResponse("releases?page=3", JsonSerializer.Serialize(new[]
        {
            Release(tagOnNextPage, 1, tagOnNextPage == "v5.8.2" ? Body : "Own notes"),
        }));
        handler.AddResponse(Post, Article);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "5.8.3", null, CancellationToken.None);

        await Assert.That(result?.Text).Contains(expected);
    }

    [Test]
    public async Task EnrichVersionAsync_OlderPageDoesNotAnswer_KeepsTheOwnTextAsWeakNotes()
    {
        var (enricher, handler) = CreateEnricher();
        Lists(handler, [.. Enumerable.Range(0, 99).Select(i => Release($"v9.{i}.0", 200 - i, "Own notes")), Release("v5.8.3", 30)]);
        handler.AddResponse("releases?page=2", HttpStatusCode.BadGateway, "");
        handler.AddResponse(Post, Article);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "5.8.3", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo(Body);
        await Assert.That(result?.Kind).IsEqualTo(EnrichmentKind.Unspecified);
    }

    [Test]
    public async Task EnrichVersionAsync_PageMoreThanAYearOlder_EndsTheSearch()
    {
        var (enricher, handler) = CreateEnricher();
        Lists(handler, [Release("v5.8.3", 30), .. Enumerable.Range(0, 99).Select(i => Release($"v4.{99 - i}.0", -400 - i, "Own notes"))]);
        handler.AddResponse(Post, Article);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "5.8.3", null, CancellationToken.None);

        await Assert.That(result?.Url).IsEqualTo(Post);
        await Assert.That(handler.SentRequests).Count().IsEqualTo(2);
    }

    [Test]
    public async Task EnrichVersionAsync_ArticlesThatDifferOnlyInTheirQuery_AreTwoArticles()
    {
        var (enricher, handler) = CreateEnricher();
        Lists(handler, Release("v2.1.0", 9, "Release notes: https://example.com/?p=11"), Release("v2.0.0", 1, "Release notes: https://example.com/?p=10"));
        handler.AddResponse("example.com/?p=11", "<!doctype html><title>Pkg 2.1</title><p>New</p>");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "2.1.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("New");
    }

    [Test]
    public async Task EnrichVersionAsync_PageOfManyVersions_GivesEachReleaseItsSection()
    {
        const string body = "Changelog: https://example.com/changelog#16-6-1";
        var (enricher, handler) = CreateEnricher();
        Lists(handler, Release("v16.6.1", 2, body), Release("v16.6.0", 1, body));
        handler.AddResponse("example.com/changelog", "<!doctype html><h2>16.6.1</h2><p>Fix</p><h2>16.6.0</h2><p>New</p>");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "16.6.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("## 16.6.1\n\nFix");
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound, EnrichmentKind.PublishedRelease)]
    [Arguments(HttpStatusCode.BadGateway, EnrichmentKind.Unspecified)]
    public async Task EnrichVersionAsync_PageThatDoesNotAnswer_KeepsTheOwnTextAndRetriesATemporaryError(
        HttpStatusCode status, EnrichmentKind kind)
    {
        var gaps = ReadGaps.Track();
        var (enricher, handler) = CreateEnricher();
        Lists(handler, Release("v5.8.2", 1));
        handler.AddResponse(Post, status, "");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "5.8.2", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo(Body);
        await Assert.That(result?.Kind).IsEqualTo(kind).Because("a scan asks again only for weak notes");
        await Assert.That(gaps.Any).IsEqualTo(status == HttpStatusCode.BadGateway);
    }
}
