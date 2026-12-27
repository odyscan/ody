using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.Orchestration.Enrichers.Tests.GitHubChangelogEnricherSetup;

namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class GitHubChangelogEnricherListedPageTests
{
    private const string PageUrl = "https://changelog.highcharts.com/";

    /// <summary>Each product of the vendor has its own section for the same version.</summary>
    private const string Page = """
        <!doctype html><title>Changelog</title><body><h1>Changelog</h1>
        <h2>Highcharts Gantt v13.1.1</h2><ul><li>Gantt fix</li></ul>
        <h2>Highcharts v13.1.1</h2><ul><li>Chart fix</li></ul>
        <h2>Highcharts Dashboards v13.1.1</h2><ul><li>Dashboard fix</li></ul>
        <h2>Highcharts Maps v13.1.1</h2><p>For every map.</p><ol><li>Removed mapNav.</li></ol><pre>- a sample</pre>
        <ul><li><b>Breaking:</b><ul><li>mapView moved.</li></ul></li></ul>
        <h2>Highcharts v13.1.0</h2><ul><li>Older fix</li></ul>
        <details class="upgrade-notes"><summary> <span class="upgrade-label">UPGRADE NOTES</span> <span class="upgrade-toggle">
        <span class="toggle-expand">EXPAND</span> <span class="toggle-collapse">COLLAPSE</span> </span> </summary>
        <div class="upgrade-content"><ul><li>Use b instead of a.</li></ul></div></details></body>
        """;

    [Test]
    public async Task EnrichVersionAsync_ListedPageWithOtherProducts_AddsTheirSectionsWithTheProductOnEachItem()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("changelog.highcharts.com", Page);

        var notes = await enricher.EnrichVersionAsync(MakeSource(url: PageUrl), "13.1.1", null, CancellationToken.None);

        await Assert.That(notes).IsEqualTo(new VersionEnrichment(
            ScanSourceType.Changelog,
            "## Highcharts v13.1.1\n\n- Chart fix\n\n"
            + "## Highcharts Maps v13.1.1\n\nFor every map.\n\n1. Highcharts Maps - Removed mapNav.\n\n```\n- a sample\n```\n\n"
            + "- **Breaking:**\n  - Highcharts Maps - mapView moved.\n\n"
            + "## Highcharts Gantt v13.1.1\n\n- Highcharts Gantt - Gantt fix",
            PageUrl,
            EnrichmentKind.ChangelogSection));
    }

    /// <summary>The page's own markup, whose heading holds the words of its button too.</summary>
    [Test]
    public async Task EnrichVersionAsync_ListedPageWithCollapsedUpgradeNotes_GivesThemAHeading()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("changelog.highcharts.com", Page);

        var notes = await enricher.EnrichVersionAsync(MakeSource(url: PageUrl), "13.1.0", null, CancellationToken.None);

        await Assert.That(notes!.Text).IsEqualTo(
            "## Highcharts v13.1.0\n\n- Older fix\n\n###### UPGRADE NOTES EXPAND COLLAPSE\n\n- Use b instead of a.");
    }

    [Test]
    [Arguments("2.0.0-listed-absent", Page, "absent")]
    [Arguments("2.0.0-listed-redesigned", "<!doctype html><title>Changelog</title><p>See our blog</p>", "unreadable")]
    public async Task EnrichVersionAsync_ListedPageWithoutTheVersion_SaysWhyOnTheSpanAndInTheLog(string version, string page, string miss)
    {
        var activities = GitHubReleasesEnricherSetup.ListenForEnricherActivities();
        var (enricher, handler, logger) = CreateEnricherWithLogger();
        handler.AddResponse("changelog.highcharts.com", page);

        await enricher.EnrichVersionAsync(MakeSource(url: PageUrl), version, null, CancellationToken.None);

        var span = activities.Single(activity => activity.GetTagItem("version") as string == version);
        await Assert.That(span.GetTagItem("enrichment.miss")).IsEqualTo(miss);
        await Assert.That(logger.Debugs.Single()).Contains(version);
    }

    [Test]
    public async Task EnrichVersionAsync_ListedPage_IsReadWithoutTheSourcesCredential()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("changelog.highcharts.com", Page);
        var source = MakeSource(url: PageUrl, credential: new AuthCredential("secret", CredentialScheme.BearerToken));

        await enricher.EnrichVersionAsync(source, "13.1.1", null, CancellationToken.None);

        await Assert.That(handler.SentRequests.Single().Headers.Authorization).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_ListedPageWithoutTheVersion_GivesNothing()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("changelog.highcharts.com", Page);

        await Assert.That(await enricher.EnrichVersionAsync(MakeSource(url: PageUrl), "12.0.0", null, CancellationToken.None)).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_PageThatIsNotListed_IsNotRequested()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("example.com", Page);

        var notes = await enricher.EnrichVersionAsync(
            MakeSource(url: "https://example.com/changelog"), "13.1.1", null, CancellationToken.None);

        await Assert.That(notes).IsNull();
        await Assert.That(handler.SentRequests).IsEmpty();
    }

    [Test]
    public async Task EnrichVersionAsync_ListedPageThatIsDown_ThrowsAsTransient()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("changelog.highcharts.com", HttpStatusCode.BadGateway, "");

        await Assert.That(async () => await enricher.EnrichVersionAsync(MakeSource(url: PageUrl), "13.1.1", null, CancellationToken.None))
            .Throws<TransientHttpRequestException>();
    }

    [Test]
    public async Task EnrichVersionAsync_ListedPageThatIsGone_Throws()
    {
        var (enricher, handler) = CreateEnricher();
        handler.AddResponse("changelog.highcharts.com", HttpStatusCode.NotFound, "");

        await Assert.That(async () => await enricher.EnrichVersionAsync(MakeSource(url: PageUrl), "13.1.1", null, CancellationToken.None))
            .Throws<HttpRequestException>().WithMessageContaining(PageUrl);
    }
}
