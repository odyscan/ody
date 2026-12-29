using Microsoft.Extensions.Logging;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubReleasesEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubReleasesEnricherMissTests
{
    /// <summary>
    /// No releases is one fact about the repository, so it is warned where the list is fetched, not once
    /// per version.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_RepoPublishesNoReleases_LogsOncePerReleaseList()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, "[]");

        await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(MakeSource(), "2.0.0", null, CancellationToken.None);

        await Assert.That(logger.Infos.SingleOrDefault()).IsNotNull().And.Contains("owner/repo");
    }

    [Test]
    public async Task EnrichVersionAsync_NotesFound_LogsNothingAboveDebug()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, MakeReleaseListJson("1.0.0"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(logger.Entries.Where(e => e.Level > LogLevel.Debug)).IsEmpty()
            .Because("a scan reads many versions, so a line for each would fill the log");
    }

    /// <summary>Releases exist but none reads as a version: a tag convention this enricher cannot read yet.</summary>
    [Test]
    public async Task EnrichVersionAsync_NoReleaseTagReadsAsAVersion_LogsTheRepoAndVersion()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, MakeReleaseListJson("nightly", "release-2024-01"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "13.0.1", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        var warning = ReleaseMisses(logger).SingleOrDefault();
        await Assert.That(warning).IsNotNull();
        await Assert.That(warning!).Contains("13.0.1");
        await Assert.That(warning).Contains("owner/repo");
    }

    /// <summary>
    /// The repository names other versions but not this one. A real gap, but a quiet gap reads the same as a
    /// lost one.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_OtherVersionsTaggedButNotThisOne_LogsTheVersion()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, MakeReleaseListJson("13.0.4"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "9.9.9", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(ReleaseMisses(logger).SingleOrDefault()).IsNotNull().And.Contains("9.9.9");
    }

    /// <summary>Each version is its own fact, so each one that misses says so.</summary>
    [Test]
    public async Task EnrichVersionAsync_TwoVersionsMiss_LogsEach()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(ListUrl, MakeReleaseListJson("release-2024-01"));
        var source = MakeSource();

        await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(source, "2.0.0", null, CancellationToken.None);

        await Assert.That(ReleaseMisses(logger).Count()).IsEqualTo(2);
    }

    /// <summary>Some hosts sample logs and read traces, so the ending must be on both.</summary>
    [Test]
    [Arguments("13.0.1", "release-2024-01", "unreadable")]
    [Arguments("9.9.9", "13.0.4", "absent")]
    public async Task EnrichVersionAsync_Miss_TagsTheSpanWithItsEnding(
        string version, string listedTag, string expectedEnding)
    {
        var activities = ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, MakeReleaseListJson(listedTag));

        var result = await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        await Assert.That(result).IsNull();
        var endings = activities
            .Where(activity => activity.GetTagItem("version")?.ToString() == version)
            .Select(activity => activity.GetTagItem("enrichment.miss")?.ToString());
        await Assert.That(endings).Contains(expectedEnding);
    }

    /// <summary>A repository with no releases at all is a real gap, not a convention we cannot read.</summary>
    [Test]
    public async Task EnrichVersionAsync_NoReleasesAtAll_TagsTheSpanNoSource()
    {
        var activities = ListenForEnricherActivities();
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse(ListUrl, "[]");

        await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        var endings = activities.Select(activity => activity.GetTagItem("enrichment.miss")?.ToString());
        await Assert.That(endings).Contains("no-source");
    }
}
