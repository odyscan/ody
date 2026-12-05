using System.Text.Json;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherMajorDroppedTests
{
    [Test]
    [Arguments("r186", "0.186.0", 16)]
    [Arguments("v33.5", "3.33.5", 0)]
    [Arguments("v33.5", "3.33.5", -30)]
    [Arguments("r186.0", "0.186.0", 30)]
    [Arguments("r186-beta.1", "0.186.0-beta.1", 0)]
    [Arguments("r186+build5", "0.186.0+build5", 0)]
    [Arguments("v5", "2.5", 0)]
    public async Task EnrichVersionAsync_TagDroppingTheMajorWithinThirtyDaysOfThePublish_Matches(
        string tagName, string version, int releasedDaysAfterPublish)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson((tagName, PublishedAt.AddDays(releasedDaysAfterPublish))));

        var result = await enricher.EnrichVersionAsync(MakeSource(), version, PublishedAt, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo($"Notes for {tagName}")
            .Because("some repositories drop the first number: three.js tags 0.186.0 as r186, Google.Protobuf tags 3.33.5 as v33.5");
    }

    [Test]
    [Arguments(31)]
    [Arguments(-31)]
    public async Task EnrichVersionAsync_TagDroppingTheMajorOverThirtyDaysFromThePublish_DoesNotMatch(int releasedDaysAfterPublish)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson(("r186", PublishedAt.AddDays(releasedDaysAfterPublish))));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "0.186.0", PublishedAt, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_TagDroppingTheMajorAndNoPublishDate_DoesNotMatch()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson(("r186", PublishedAt)));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "0.186.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    [Arguments("v3.33.5")]
    [Arguments("Google.Protobuf-3.33.5")]
    [Arguments("csharp/3.33.5")]
    public async Task EnrichVersionAsync_EarlierRuleMatches_TagDroppingTheMajorIsNotUsed(string earlierRuleTag)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson(("v33.5", PublishedAt), (earlierRuleTag, PublishedAt)));

        var result = await enricher.EnrichVersionAsync(
            MakeSource(packageId: "Google.Protobuf"), "3.33.5", PublishedAt, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo($"Notes for {earlierRuleTag}")
            .Because("the tag dropping the first number is inside the window too, so only rule order keeps it out");
    }

    [Test]
    public async Task EnrichVersionAsync_TagWithAsManyNumbersAsTheVersion_IsNotATagDroppingTheMajor()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson(("v0.1.0", PublishedAt.AddDays(1))));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "0.0.1", PublishedAt, CancellationToken.None);

        await Assert.That(result).IsNull()
            .Because("0.0.1 without its major is 0.1, but v0.1.0 names as many numbers as 0.0.1, so it is the next version's own tag");
    }

    [Test]
    [Arguments("r186", "186")]
    [Arguments("r2", "1-beta.2")]
    public async Task EnrichVersionAsync_SingleNumberVersion_HasNoTagDroppingTheMajor(string tagName, string version)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson((tagName, PublishedAt)));

        var result = await enricher.EnrichVersionAsync(MakeSource(), version, PublishedAt, CancellationToken.None);

        await Assert.That(result).IsNull().Because("the dot in 1-beta.2 is the suffix's, not a second number's");
    }

    [Test]
    [Arguments("latest")]
    [Arguments("nightly")]
    public async Task EnrichVersionAsync_TagWithNoNumber_IsNotATagDroppingTheMajor(string tagName)
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson((tagName, PublishedAt)));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "0.186.0", PublishedAt, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_TagDroppingTheMajorWithNoReleaseDate_DoesNotMatch()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(new[]
        {
            new { tag_name = "r186", body = "Notes for r186", draft = false, published_at = (DateTime?)null },
        }));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "0.186.0", PublishedAt, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_DraftTagDroppingTheMajor_DoesNotMatch()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, JsonSerializer.Serialize(new[] { MakeRelease("r186", draft: true, publishedAt: PublishedAt) }));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "0.186.0", PublishedAt, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_SeveralTagsDroppingTheMajorInTheWindow_MatchesTheOneReleasedClosestToThePublish()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeDatedReleaseListJson(
            ("r186.0", PublishedAt.AddDays(20)), ("release-186.0", PublishedAt.AddDays(2))));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "0.186.0", PublishedAt, CancellationToken.None);

        await Assert.That(result?.Text).IsEqualTo("Notes for release-186.0");
    }
}
