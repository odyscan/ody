using Odyssey.Orchestration.Scanning.Models;
using Odyssey.OpenCli.Commands.Scan;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Scan;

/// <summary>The whole <c>ody scan</c> JSON envelope, field by field.</summary>
public sealed class ScanJsonWriterTests
{
    /// <summary>
    /// A failed result keeps its error and an ok one has null; a parked source with no remedy has null. Pretty, so
    /// the expected text reads as JSON.
    /// </summary>
    [Test]
    public async Task Write_AFailedAndAnOkResultAndAParkedSource_WritesEveryField()
    {
        var outcome = new ScanOutcome(
            "/repo",
            [Result("Broken", ScanIntegrationStatus.Failed, "registry blew up"), Result("Working", ScanIntegrationStatus.Ok, "")],
            [],
            PrunedReports: 2,
            new TransitiveScanSummary(new TransitiveScanResult(3, 1, 1, 2, 1), ["npm"]))
        {
            ParkedSources = [new ParkedSourceSummary("changelog", EnrichmentEnding.RateLimited, 1, 4, Remedy: "")],
        };
        var sw = new StringWriter();

        ScanJsonWriter.Write(sw, outcome, pretty: true);

        await Assert.That(sw.ToString().ReplaceLineEndings("\n").TrimEnd()).IsEqualTo(Expected);
    }

    private const string Expected = """
        {
          "command": "scan",
          "path": "/repo",
          "results": [
            {
              "ecosystem": "nuget",
              "identifier": "Broken",
              "currentVersion": "1.0.0",
              "status": "failed",
              "versionsFound": 2,
              "reportsCreated": 1,
              "suppressed": 0,
              "securityOverrides": 0,
              "securityAdvisories": 0,
              "notVulnChecked": 1,
              "credentialWithheld": false,
              "error": "registry blew up"
            },
            {
              "ecosystem": "nuget",
              "identifier": "Working",
              "currentVersion": "1.0.0",
              "status": "ok",
              "versionsFound": 2,
              "reportsCreated": 1,
              "suppressed": 0,
              "securityOverrides": 0,
              "securityAdvisories": 0,
              "notVulnChecked": 1,
              "credentialWithheld": false,
              "error": null
            }
          ],
          "credentialDenials": [],
          "parkedSources": [
            {
              "sourceType": "changelog",
              "reason": "rate-limited",
              "integrations": 1,
              "versionsWithoutNotes": 4,
              "remedy": null
            }
          ],
          "notesGaps": [],
          "transitive": {
            "checked": 3,
            "securityAdvisories": 1,
            "reportsCreated": 1,
            "notVulnChecked": 2,
            "privateFeed": 1,
            "noLockFile": [
              "npm"
            ]
          },
          "summary": {
            "scanned": 2,
            "withNewVersions": 2,
            "reportsCreated": 2,
            "suppressed": 0,
            "securityOverrides": 0,
            "securityAdvisories": 0,
            "notVulnChecked": 2,
            "pruned": 2,
            "failed": 1,
            "credentialDenied": 0,
            "notesRecovered": 2,
            "notesUpgraded": 0,
            "reportsUpdated": 0
          }
        }
        """;

    private static ScanIntegrationResult Result(string identifier, ScanIntegrationStatus status, string error) =>
        new(
            new InventoryEntry
            {
                Id = Guid.NewGuid(),
                Ecosystem = "nuget",
                Identifier = identifier,
                ResolvedVersion = "1.0.0",
                DiscoveredAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            },
            VersionsFound: 2,
            ReportsCreated: 1,
            Suppressed: 0,
            Overrides: 0,
            NotChecked: 1,
            Vulnerable: 0,
            Status: status,
            Error: error)
        {
            NotesRecovered = 1,
        };
}
