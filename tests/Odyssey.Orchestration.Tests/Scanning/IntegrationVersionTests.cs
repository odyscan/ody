using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class IntegrationVersionTests
{
    [Test]
    public async Task Unheld_CandidateWithNoReleaseDate_StoresNone()
    {
        var version = IntegrationVersion.Unheld(new VersionInfo("1.0.0", null));

        await Assert.That(version.ReleasedAt).IsNull();
    }

    [Test]
    [Arguments("", "https://example.test/changelog")]
    [Arguments("- Added a thing", "")]
    public async Task For_UnreadNotesPage_IsKeptOnlyWithoutNotes(string notes, string expectedPage)
    {
        VersionEnrichment[] enrichments =
            notes.Length == 0 ? [] : [new VersionEnrichment(ScanSourceType.GitHubReleases, notes, Kind: EnrichmentKind.PublishedRelease)];

        var version = IntegrationVersion.For(new VersionDelta("1.0.0", DateTime.UnixEpoch, enrichments, null)
        {
            UnreadNotesPage = "https://example.test/changelog",
            Homepage = "https://example.test/",
        });

        await Assert.That(version.UnreadNotesPage).IsEqualTo(expectedPage);
        await Assert.That(version.Homepage).IsEqualTo("https://example.test/");
    }
}
