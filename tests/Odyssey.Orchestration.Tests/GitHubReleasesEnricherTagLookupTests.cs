using Odyssey.Abstractions.Security.CredentialTrust;
using System.Net;
using System.Text.Json;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherTagLookupTests
{
    /// <summary>
    /// One page holds the newest 100 releases. An older version is looked up directly, which is cheaper than
    /// walking every page.
    /// </summary>
    [Test]
    [Arguments("1.3.1")]
    [Arguments("v1.3.1")]
    public async Task EnrichVersionAsync_VersionOlderThanTheNewestPage_LooksTheTagUpDirectly(string tag)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse($"releases/tags/{tag}", JsonSerializer.Serialize(MakeRelease(tag)));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).IsEqualTo($"Notes for {tag}");
    }

    [Test]
    public async Task EnrichVersionAsync_VersionOlderThanTheNewestPage_LooksItUpUnderTheLearnedPrefix()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 100).Select(i => $"Pkg-v9.{i}.0")]));
        handler.AddResponse("releases/tags/Pkg-v1.3.1", JsonSerializer.Serialize(MakeRelease("Pkg-v1.3.1")));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "pkg"), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for Pkg-v1.3.1")
            .Because("a version beyond the first page is looked up first under the prefix that page shows for the package");
        await Assert.That(TagLookups(handler).Count()).IsEqualTo(1);
    }

    [Test]
    public async Task EnrichVersionAsync_ScopedPackageOlderThanTheNewestPage_LooksItUpUnderItsUnscopedPrefix()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 100).Select(i => $"api/v1.9{i}.0")]));
        handler.AddResponse("releases/tags/api%2Fv1.3.1", JsonSerializer.Serialize(MakeRelease("api/v1.3.1")));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "@opentelemetry/api"), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for api/v1.3.1");
        await Assert.That(TagLookups(handler).Count()).IsEqualTo(1);
    }

    [Test]
    public async Task EnrichVersionAsync_NoTagBeyondThePageUnderTheLearnedPrefix_FallsBackToBareThenV()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 100).Select(i => $"Pkg-v9.{i}.0")]));
        handler.AddResponse("releases/tags/v1.3.1", JsonSerializer.Serialize(MakeRelease("v1.3.1")));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "pkg"), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for v1.3.1");
        await Assert.That(TagLookups(handler))
            .IsEquivalentTo(
                ["/repos/owner/repo/releases/tags/Pkg-v1.3.1", "/repos/owner/repo/releases/tags/1.3.1",
                    "/repos/owner/repo/releases/tags/v1.3.1"],
                CollectionOrdering.Matching);
    }

    [Test]
    public async Task EnrichVersionAsync_SiblingSpellsTheVersionOnAFullPage_LooksUpThePackagesOwnTagFirst()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(
            [.. Enumerable.Range(0, 99).Select(i => $"Pkg_9.{i}.0"), "Pkg.Batch_1.3.1"]));
        handler.AddResponse("releases/tags/Pkg_1.3.1", JsonSerializer.Serialize(MakeRelease("Pkg_1.3.1")));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "Pkg"), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for Pkg_1.3.1")
            .Because("the package's own tag beyond the page beats a sibling's lone spelling on it");
    }

    [Test]
    public async Task EnrichVersionAsync_SiblingsBareTagOnAFullPage_LooksUpThePackagesOwnTagFirst()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(
            [.. Enumerable.Range(0, 99).Select(i => $"Pkg_9.{i}.0"), "v1.3.1"]));
        handler.AddResponse("releases/tags/Pkg_1.3.1", JsonSerializer.Serialize(MakeRelease("Pkg_1.3.1")));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "Pkg"), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for Pkg_1.3.1")
            .Because("the package's own tag beyond the page beats a sibling's bare tag on it");
    }

    [Test]
    public async Task EnrichVersionAsync_BareTagOnAFullPageAndNoOwnTagBeyondIt_TakesTheBareAfterOneLookup()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(
            [.. Enumerable.Range(0, 99).Select(i => $"Pkg_9.{i}.0"), "v1.3.1"]));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "Pkg"), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for v1.3.1");
        await Assert.That(TagLookups(handler).Count()).IsEqualTo(1)
            .Because("the bare tag is already on the page, so only the package's own spelling is worth a request");
    }

    [Test]
    public async Task EnrichVersionAsync_LoneSpellingOnAFullPageAndNoTagBeyondIt_Matches()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(
            [.. Enumerable.Range(0, 99).Select(i => $"core-9.{i}.0"), "core-1.3.1"]));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "Org.Api"), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for core-1.3.1");
    }

    [Test]
    public async Task EnrichVersionAsync_PaddedTagBeyondThePage_LooksItUpAfterTheExactSpellings()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse("releases/tags/4.6.0", HttpStatusCode.NotFound, "");
        handler.AddResponse("releases/tags/4.6", JsonSerializer.Serialize(MakeRelease("4.6")));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "4.6.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for 4.6")
            .Because("MSAL tags 4.6.0 as 4.6 past its first page, and padded spellings are asked after the exact ones in the "
                + "page's own convention: bare here");
        await Assert.That(TagLookups(handler))
            .IsEquivalentTo(
                ["/repos/owner/repo/releases/tags/4.6.0", "/repos/owner/repo/releases/tags/v4.6.0",
                    "/repos/owner/repo/releases/tags/4.6"],
                CollectionOrdering.Matching);
    }

    [Test]
    public async Task EnrichVersionAsync_NoPaddedTagBeyondAVTaggedPage_AsksEachPaddingOnceWithV()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 100).Select(i => $"v9.{i}.0")]));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "4.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(TagLookups(handler))
            .IsEquivalentTo(
                ["/repos/owner/repo/releases/tags/4.0.0", "/repos/owner/repo/releases/tags/v4.0.0",
                    "/repos/owner/repo/releases/tags/v4", "/repos/owner/repo/releases/tags/v4.0",
                    "/repos/owner/repo/releases/tags/v4.0.0.0"],
                CollectionOrdering.Matching);
    }

    [Test]
    public async Task EnrichVersionAsync_NoPaddedTagBeyondThePageUnderTheLearnedPrefix_AsksEachPaddingOnceUnderIt()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 100).Select(i => $"Pkg-v9.{i}.0")]));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "pkg"), "4.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(TagLookups(handler))
            .IsEquivalentTo(
                ["/repos/owner/repo/releases/tags/Pkg-v4.0.0", "/repos/owner/repo/releases/tags/Pkg-v4",
                    "/repos/owner/repo/releases/tags/Pkg-v4.0", "/repos/owner/repo/releases/tags/Pkg-v4.0.0.0",
                    "/repos/owner/repo/releases/tags/4.0.0", "/repos/owner/repo/releases/tags/v4.0.0"],
                CollectionOrdering.Matching);
    }

    [Test]
    public async Task EnrichVersionAsync_PaddedTagBeyondThePageUnderTheLearnedPrefix_IsAskedBeforeTheBareTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 100).Select(i => $"Pkg-v9.{i}.0")]));
        handler.AddResponse("releases/tags/Pkg-v4.6.0", HttpStatusCode.NotFound, "");
        handler.AddResponse("releases/tags/Pkg-v4.6", JsonSerializer.Serialize(MakeRelease("Pkg-v4.6")));
        handler.AddResponse("releases/tags/4.6.0", JsonSerializer.Serialize(MakeRelease("4.6.0")));

        var result = await enricher.EnrichVersionAsync(MakeSource(packageId: "pkg"), "4.6.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for Pkg-v4.6");
    }

    /// <summary>
    /// A page GitHub did not fill is the repository's whole history, so a version missing from it is
    /// missing everywhere.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_VersionAbsentFromAPartialPage_DoesNotProbeTags()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson("13.0.4"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    /// <summary>
    /// A page whose tags none read as a version says the repository tags in a convention this enricher
    /// cannot see. The tag endpoint is asked in that same convention, so it has no better answer.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_NoTagOnAFullPageReadsAsAVersion_DoesNotProbeTags()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(
            [.. Enumerable.Range(0, 100).Select(i => $"release-2024-{i:00}")]));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    /// <summary>
    /// A full page holds every release newer than its oldest one, so a version published well after that is
    /// not on a later page either. react's canary builds have no release and cost three lookups each.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_VersionPublishedAfterThePagesOldestRelease_DoesNotProbeTags()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, FullPageDatedFrom(PublishedAt));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(), "19.0.0-canary-1", PublishedAt.AddDays(31), CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(-1)]
    [Arguments(29)]
    [Arguments(30)]
    public async Task EnrichVersionAsync_VersionPublishedBeforeOrNearThePagesOldestRelease_LooksTheTagUp(int days)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, FullPageDatedFrom(PublishedAt));
        handler.AddResponse("releases/tags/1.3.1", JsonSerializer.Serialize(MakeRelease("1.3.1")));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(), "1.3.1", PublishedAt.AddDays(days), CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for 1.3.1")
            .Because("a release can be dated apart from its registry publish, so the page's oldest date gets slack");
    }

    [Test]
    public async Task EnrichVersionAsync_VersionWithNoPublishDate_LooksTheTagUp()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, FullPageDatedFrom(PublishedAt));
        handler.AddResponse("releases/tags/1.3.1", JsonSerializer.Serialize(MakeRelease("1.3.1")));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for 1.3.1");
    }

    [Test]
    public async Task EnrichVersionAsync_FullPageWithNoReleaseDates_LooksTheTagUp()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(Enumerable.Range(0, 100).Select(i => new
        {
            tag_name = $"9.{i}.0",
            body = "notes",
            draft = false,
            published_at = (DateTime?)null,
        })));
        handler.AddResponse("releases/tags/1.3.1", JsonSerializer.Serialize(MakeRelease("1.3.1")));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(), "1.3.1", PublishedAt.AddYears(1), CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for 1.3.1");
    }

    /// <summary>
    /// The accepted cost of the date bound: a package whose own release is beyond the page although its registry
    /// publish is not takes a sibling's bare tag from the page.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_OwnTagBeyondThePageButPublishedAfterIt_TakesTheSiblingsBareTag()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson(
            [.. Enumerable.Range(0, 99).Select(i => ($"Pkg_9.{i}.0", PublishedAt.AddDays(i))), ("v1.3.1", PublishedAt)]));
        handler.AddResponse("releases/tags/Pkg_1.3.1", JsonSerializer.Serialize(MakeRelease("Pkg_1.3.1")));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "Pkg"), "1.3.1", PublishedAt.AddDays(60), CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for v1.3.1");
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    private static string FullPageDatedFrom(DateTime oldest) =>
        MakeDatedReleaseListJson([.. Enumerable.Range(0, 100).Select(i => ($"9.{i}.0", oldest.AddDays(i)))]);

    [Test]
    public async Task EnrichVersionAsync_FullPageOfVersionTagsAndOneOtherTag_StillLooksTheTagUp()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 99).Select(i => $"9.{i}.0"), "nightly"]));

        await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Select(request => request.RequestUri!.AbsolutePath))
            .Contains("/repos/owner/repo/releases/tags/1.3.1")
            .Because("one tag such as \"nightly\" among version tags does not hide the rest");
    }

    [Test]
    public async Task EnrichVersionAsync_BareTagOnAFullPageAndNoPackagePrefix_SendsOnlyTheListRequest()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson([.. Enumerable.Range(0, 99).Select(i => $"9.{i}.0"), "1.0.0"]));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for 1.0.0");
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1)
            .Because("with no package prefix, the bare tag on the page is the answer, so no lookup is worth a request");
    }

    [Test]
    [Arguments("9.{0}.0", "v9.99.0", "v")]
    [Arguments("v0.{0}.0", "v0.99.0", "v")]
    [Arguments("9.{0}.0", "vnext", "")]
    public async Task EnrichVersionAsync_PaddedLookupBeyondThePage_TakesThePagesVConvention(
        string otherTagFormat, string lastTag, string expectedPrefix)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(
            [.. Enumerable.Range(0, 99).Select(i => string.Format(otherTagFormat, i)), lastTag]));

        await enricher.EnrichVersionAsync(MakeSource(), "4.0.0", null, CancellationToken.None);

        await Assert.That(TagLookups(handler))
            .IsEquivalentTo(
                ["/repos/owner/repo/releases/tags/4.0.0", "/repos/owner/repo/releases/tags/v4.0.0",
                    $"/repos/owner/repo/releases/tags/{expectedPrefix}4", $"/repos/owner/repo/releases/tags/{expectedPrefix}4.0",
                    $"/repos/owner/repo/releases/tags/{expectedPrefix}4.0.0.0"],
                CollectionOrdering.Matching)
            .Because("padded lookups carry \"v\" when any tag on the page is \"v\" and a digit, v0.x included");
    }

    [Test]
    public async Task EnrichVersionAsync_TagListRead_LooksUpOnlyTheTagThatExists()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse(TagListUrl, TagList("v1.3.1", "9.0.0"));
        handler.AddResponse("releases/tags/v1.3.1", JsonSerializer.Serialize(MakeRelease("v1.3.1")));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for v1.3.1");
        await Assert.That(TagLookups(handler)).IsEquivalentTo(["/repos/owner/repo/releases/tags/v1.3.1"]);
    }

    [Test]
    public async Task EnrichVersionAsync_NoTagForAnyVersion_ReadsTheTagListOnceAndLooksNothingUp()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse(TagListUrl, TagList("9.0.0"));

        foreach (var version in new[] { "1.3.1", "1.3.2", "1.3.3" })
            await Assert.That(await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None)).IsNull();

        await Assert.That(TagLookups(handler)).IsEmpty()
            .Because("an AWS SDK package has hundreds of versions its repository never tagged, and each lookup spends quota");
        await Assert.That(TagListReads(handler)).IsEqualTo(1);
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound)]
    [Arguments(HttpStatusCode.InternalServerError)]
    [Arguments(HttpStatusCode.TooManyRequests)]
    public async Task EnrichVersionAsync_TagListCannotBeRead_LooksTagsUpAndAsksForTheListOnce(HttpStatusCode status)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse(TagListUrl, status, string.Empty);
        handler.AddResponse("releases/tags/1.3.1", JsonSerializer.Serialize(MakeRelease("1.3.1")));
        handler.AddResponse("releases/tags/1.3.2", JsonSerializer.Serialize(MakeRelease("1.3.2")));

        var first = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);
        var second = await enricher.EnrichVersionAsync(MakeSource(), "1.3.2", null, CancellationToken.None);

        await Assert.That(first?.Text).IsEqualTo("Notes for 1.3.1");
        await Assert.That(second?.Text).IsEqualTo("Notes for 1.3.2");
        await Assert.That(TagListReads(handler)).IsEqualTo(1);
    }

    private const string TagListUrl = "github.com/owner/repo.git/git-upload-pack";

    private static string TagList(params string[] tags) =>
        string.Concat(tags.Select(tag => $"003d{new string('a', 40)} refs/tags/{tag}\n")) + "0000";

    private static int TagListReads(FakeHttpMessageHandler handler) =>
        handler.SentRequests.Count(request => request.RequestUri!.AbsoluteUri.EndsWith(TagListUrl, StringComparison.Ordinal));

    [Test]
    public async Task EnrichVersionAsync_TagLookupWithBearerCredential_SetsAuthorizationHeader()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        var credential = new AuthCredential("secret-token", CredentialScheme.BearerToken);

        await enricher.EnrichVersionAsync(MakeSource(credential: credential), "1.3.1", null, CancellationToken.None);

        var tagLookups = handler.SentRequests.Where(request => request.RequestUri!.AbsolutePath.Contains("/releases/tags/")).ToList();
        await Assert.That(tagLookups).IsNotEmpty();
        foreach (var lookup in tagLookups)
        {
            await Assert.That(lookup.Headers.Authorization?.Parameter).IsEqualTo("secret-token")
                .Because("a private repository's tags are as private as its release list");
        }
    }

    /// <summary>
    /// A draft's notes are private until it is published, so an authenticated lookup must not pass them to
    /// readers without access to the repository.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_TagEndpointReturnsADraft_IsNotUsed()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse("releases/tags/", JsonSerializer.Serialize(MakeRelease("1.3.1", draft: true)));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_RepoPublishesNoReleases_DoesNotProbeTags()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, "[]");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests.Count).IsEqualTo(1);
    }

    /// <summary>A terminal answer for one tag spelling says nothing about the other.</summary>
    [Test]
    public async Task EnrichVersionAsync_TerminalOnTheFirstTagSpelling_StillTriesTheSecond()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeFullReleaseListJson());
        handler.AddResponse("releases/tags/1.3.1", HttpStatusCode.Unauthorized, string.Empty);
        handler.AddResponse("releases/tags/v1.3.1", JsonSerializer.Serialize(MakeRelease("v1.3.1")));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.3.1", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
    }
}
