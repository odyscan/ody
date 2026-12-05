using System.Collections.Concurrent;
using System.Diagnostics;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherUnreadableTests
{
    /// <summary>
    /// Real content arrived and nothing could be read out of it. The character count comes from the cached
    /// entry, so nothing else would catch a wrong one.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_FetchedButUnreadable_WarnsNamingTheFileVersionAndLength()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse("CHANGELOG.txt", HeaderlessChangelog);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "12.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        var warning = logger.Warnings.SingleOrDefault();
        await Assert.That(warning).IsNotNull();
        await Assert.That(warning!).Contains("CHANGELOG.txt")
            .Because("the fake ignores case, so the spelling it answers is the first one tried: upper case");
        await Assert.That(warning).Contains("12.0.0");
        await Assert.That(warning).Contains($"{HeaderlessChangelog.Length} characters");
    }

    /// <summary>
    /// "Does the file have any version header?" is not enough: the `## [1.0.0]` above is one, and it would
    /// silence a version whose header sits right there, unparsed.
    /// </summary>
    [Test]
    [Arguments("## Release 2.0.0")]
    [Arguments("## Release 2.0")]
    public async Task EnrichVersionAsync_VersionHeaderInAnUnreadableDialect_Warns(string heading)
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse(
            "/CHANGELOG.md",
            $"# Changelog\n\n## [1.0.0] - 2024-01-01\n- Initial release\n\n{heading}\n- Breaking change\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "2.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(logger.Warnings.SingleOrDefault()).IsNotNull()
            .And.Contains("found no section for version 2.0.0");
    }

    /// <summary>
    /// A release older than the file is a real gap, but a quiet gap reads the same as a lost one, so it warns
    /// too, naming the version.
    /// </summary>
    [Test]
    public async Task EnrichVersionAsync_ReadableChangelogMissingThisVersion_WarnsNamingTheVersion()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse("CHANGELOG.md", BuildChangelog("1.0.0", "- Initial release"));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "7.7.7", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(logger.Warnings.SingleOrDefault()).IsNotNull().And.Contains("7.7.7");
    }

    /// <summary>Some hosts sample logs and read traces, so the ending must be on both.</summary>
    [Test]
    [Arguments("1.2.3", HeaderlessChangelog, "unreadable")]
    [Arguments("7.7.7", ReadableChangelog, "absent")]
    [Arguments("9.9.9", BareVersionChangelog, "absent")]
    public async Task EnrichVersionAsync_Miss_TagsTheSpanWithItsEnding(
        string version, string changelog, string expectedEnding)
    {
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == OrchestrationTelemetry.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add
        };
        ActivitySource.AddActivityListener(listener);
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("/CHANGELOG.md", changelog);

        var result = await enricher.EnrichVersionAsync(MakeSource(), version, null, CancellationToken.None);

        await Assert.That(result).IsNull();
        var endings = activities
            .Where(activity => activity.GetTagItem("version")?.ToString() == version)
            .Select(activity => activity.GetTagItem("enrichment.miss")?.ToString());
        await Assert.That(endings).Contains(expectedEnding);
    }

    /// <summary>Not deduplicated on purpose: thirty-one misses are thirty-one facts.</summary>
    [Test]
    public async Task EnrichVersionAsync_TwoUnreadableVersions_WarnsForEach()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse("/CHANGELOG.md", HeaderlessChangelog);

        await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);
        await enricher.EnrichVersionAsync(MakeSource(), "2.0.0", null, CancellationToken.None);

        await Assert.That(logger.Warnings.Count()).IsEqualTo(2);
    }

    [Test]
    public async Task EnrichVersionAsync_LoneNumberHeadingsWithoutThisVersion_WarnsAsAnOrdinaryAbsence()
    {
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse("CHANGELOG.md", "# Changelog\n\n## 13\n- Change A\n\n## 12\n- Change B\n");

        var result = await enricher.EnrichVersionAsync(MakeSource(), "9.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(logger.Warnings.SingleOrDefault()).IsNotNull().And.Contains("has no section for 9.0.0")
            .Because("a file whose headings name only other versions, lone numbers among them, has a real gap, not a misread");
    }
}
