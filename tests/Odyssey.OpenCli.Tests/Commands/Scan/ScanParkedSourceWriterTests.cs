using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

/// <summary>
/// A parked source is summed over the whole scan, because each integration has its own budget and parks it again.
/// </summary>
public sealed class ScanParkedSourceWriterTests
{
    private static ScanIntegrationResult ResultParking(params ParkedSource[] parked) =>
        new(
            new InventoryEntry
            {
                Id = Guid.NewGuid(),
                Ecosystem = "nuget",
                Identifier = "TUnit",
                ResolvedVersion = "1.0.0",
                DiscoveredAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            },
            VersionsFound: 0,
            ReportsCreated: 0,
            Suppressed: 0,
            Overrides: 0,
            NotChecked: 0,
            Vulnerable: 0,
            Status: ScanIntegrationStatus.Ok,
            Error: string.Empty)
        {
            Parked = parked,
        };

    private static readonly ScanIntegrationResult[] TwoRateLimited =
    [
        ResultParking(new ParkedSource(ScanSourceType.GitHubReleases, EnrichmentEnding.RateLimited, 3)),
        ResultParking(new ParkedSource(ScanSourceType.GitHubReleases, EnrichmentEnding.RateLimited, 4)),
    ];

    private static AmbientGitHubTokenReader Reader(bool gitHubAnonymous) =>
        new(
            NullLogger.Instance,
            environmentLookup: gitHubAnonymous ? StubEnvironment.With() : StubEnvironment.With(("GITHUB_TOKEN", "ghp_abc")),
            ghCliLookup: StubGhCli.None);

    private static async Task<string> TextFor(IReadOnlyList<ScanIntegrationResult> results, bool gitHubAnonymous)
    {
        var sw = new StringWriter();
        ScanTextWriter.Write(
            OutputContext.Text(sw),
            new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None)
            {
                ParkedSources = await ParkedSourceSummary.FromAsync(results, Reader(gitHubAnonymous)),
            });
        return sw.ToString();
    }

    [Test]
    public async Task RateLimitedAcrossIntegrations_IsOneBlockWithTheTotals()
    {
        var text = await TextFor(TwoRateLimited, gitHubAnonymous: false);

        await Assert.That(text).Contains("⚠ github-releases parked (rate-limited) in 2 integration(s)");
        await Assert.That(text).Contains("7 version(s) have no release notes");
        await Assert.That(text).DoesNotContain("GITHUB_TOKEN");
    }

    [Test]
    public async Task RateLimitedGitHubReleasesWithoutAToken_NamesTheToken()
    {
        await Assert.That(await TextFor(TwoRateLimited, gitHubAnonymous: true)).Contains("GITHUB_TOKEN");
    }

    /// <summary>The read can launch gh, so a scan that hit no GitHub quota must not pay for it.</summary>
    [Test]
    public async Task NoGitHubQuotaHit_NeverReadsTheToken()
    {
        var asked = false;
        var reader = new AmbientGitHubTokenReader(NullLogger.Instance, environmentLookup: _ => { asked = true; return null; },
            ghCliLookup: StubGhCli.None);

        await ParkedSourceSummary.FromAsync(
            [ResultParking(new ParkedSource(ScanSourceType.GitHubReleases, EnrichmentEnding.Failing, 2))], reader);

        await Assert.That(asked).IsFalse();
    }

    /// <summary>A token raises a rate limit; it does nothing for a source that keeps failing.</summary>
    [Test]
    public async Task FailingSource_HasItsOwnLineAndNoTokenHint()
    {
        var text = await TextFor(
            [ResultParking(new ParkedSource(ScanSourceType.GitHubReleases, EnrichmentEnding.Failing, 2))], gitHubAnonymous: true);

        await Assert.That(text).Contains("github-releases parked (failing) in 1 integration(s)");
        await Assert.That(text).DoesNotContain("GITHUB_TOKEN");
    }

    [Test]
    public async Task NothingParked_PrintsNoLine()
    {
        await Assert.That(await TextFor([ResultParking()], gitHubAnonymous: true)).DoesNotContain("parked");
    }

    [Test]
    public async Task TheJsonEnvelope_CarriesTheSameRollUp()
    {
        var sw = new StringWriter();
        ScanJsonWriter.Write(
            sw,
            new ScanOutcome("/repo", TwoRateLimited, [], PrunedReports: 0, TransitiveScanSummary.None)
            {
                ParkedSources = await ParkedSourceSummary.FromAsync(TwoRateLimited, Reader(gitHubAnonymous: true)),
            },
            pretty: false);

        using var document = JsonDocument.Parse(sw.ToString());
        var parked = document.RootElement.GetProperty("parkedSources")[0];

        await Assert.That(parked.GetProperty("sourceType").GetString()).IsEqualTo("github-releases");
        await Assert.That(parked.GetProperty("reason").GetString()).IsEqualTo("rate-limited");
        await Assert.That(parked.GetProperty("integrations").GetInt32()).IsEqualTo(2);
        await Assert.That(parked.GetProperty("versionsWithoutNotes").GetInt32()).IsEqualTo(7);
        await Assert.That(parked.GetProperty("remedy").GetString()).Contains("GITHUB_TOKEN");
    }

    /// <summary>Later scans retry a parked source's versions; the summary says when that paid off.</summary>
    [Test]
    public async Task NotesRecoveredForStoredVersions_AreCountedInTextAndJson()
    {
        ScanIntegrationResult[] results =
        [
            ResultParking() with { NotesRecovered = 2 },
            ResultParking() with { NotesRecovered = 1 },
        ];

        await Assert.That(await TextFor(results, gitHubAnonymous: false))
            .Contains("Release notes found for 3 stored version(s) that had none");

        var sw = new StringWriter();
        ScanJsonWriter.Write(sw, new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None), pretty: false);
        using var document = JsonDocument.Parse(sw.ToString());
        await Assert.That(document.RootElement.GetProperty("summary").GetProperty("notesRecovered").GetInt32())
            .IsEqualTo(3);
    }

    [Test]
    public async Task NoNotesRecovered_PrintsNoLine()
    {
        var text = await TextFor([ResultParking()], gitHubAnonymous: false);

        await Assert.That(text).DoesNotContain("Release notes found");
        await Assert.That(text).DoesNotContain("Release notes improved");
    }

    [Test]
    public async Task NotesUpgradedForStoredVersions_AreCountedInTextAndJson()
    {
        ScanIntegrationResult[] results =
        [
            ResultParking() with { NotesUpgraded = 2 },
            ResultParking() with { NotesUpgraded = 1 },
        ];

        var text = await TextFor(results, gitHubAnonymous: false);
        await Assert.That(text).Contains("Release notes improved for 3 stored version(s)");
        await Assert.That(text).DoesNotContain("Release notes found")
            .Because("replacing a registry blurb is not finding notes where there were none");

        var sw = new StringWriter();
        ScanJsonWriter.Write(sw, new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None), pretty: false);
        using var document = JsonDocument.Parse(sw.ToString());
        await Assert.That(document.RootElement.GetProperty("summary").GetProperty("notesUpgraded").GetInt32())
            .IsEqualTo(3);
    }

    /// <summary>An updated report is not counted as created, so its new grade would otherwise go unseen.</summary>
    [Test]
    public async Task ReportsUpdated_AreCountedInTextAndJson()
    {
        ScanIntegrationResult[] results = [ResultParking() with { ReportsUpdated = 1 }, ResultParking()];

        await Assert.That(await TextFor(results, gitHubAnonymous: false))
            .Contains("Reports updated with new advisories, release notes, guides or API changes: 1");
        await Assert.That(await TextFor([ResultParking()], gitHubAnonymous: false)).DoesNotContain("Reports updated");

        var sw = new StringWriter();
        ScanJsonWriter.Write(sw, new ScanOutcome("/repo", results, [], PrunedReports: 0, TransitiveScanSummary.None), pretty: false);
        using var document = JsonDocument.Parse(sw.ToString());
        await Assert.That(document.RootElement.GetProperty("summary").GetProperty("reportsUpdated").GetInt32())
            .IsEqualTo(1);
    }
}
