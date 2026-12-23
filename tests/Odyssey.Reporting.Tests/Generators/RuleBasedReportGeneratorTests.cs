using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Npm;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Tests.Generators;

public sealed class RuleBasedReportGeneratorTests
{
    private readonly ILogger<RuleBasedReportGenerator> _logger;
    private readonly RuleBasedReportGenerator _generator;

    public RuleBasedReportGeneratorTests()
    {
        _logger = NullLogger<RuleBasedReportGenerator>.Instance;
        _generator = new RuleBasedReportGenerator(_logger, []);
    }

    [Test]
    public async Task GenerateAsync_WithSeveralChangelogs_ReadsEachOnItsOwn()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.0.0", "1.2.0", [
            new VersionChangelog(
                "1.1.0",
                DateTime.UtcNow,
                ["### Removed\n- The v1 endpoint"],
                null),
            new VersionChangelog(
                "1.2.0",
                DateTime.UtcNow,
                ["- Tidied up the internal logging"],
                null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.BreakingChanges).Count().IsEqualTo(1)
            .Because("the trailing \"### Removed\" must not claim the next document's opening line");
        await Assert.That(result.Metadata.BreakingChanges[0]).Contains("v1 endpoint");
    }

    [Test]
    public async Task GenerateAsync_FirstNotesWithItems_IsTheOnlyNotesRead()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.0.0", "1.1.0", [
            new VersionChangelog(
                "1.1.0",
                DateTime.UtcNow,
                ["### Added\n- Option groups (@abe)", "### Added\n- Option groups ([@abe])"],
                null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.NewFeatures).IsEquivalentTo(["Option groups (@abe)"])
            .Because("a version's other notes repeat the same items in their own spelling");
    }

    [Test]
    public async Task GenerateAsync_FirstNotesWithNoItems_ReadsTheNextNotes()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.0.0", "1.1.0", [
            new VersionChangelog(
                "1.1.0",
                DateTime.UtcNow,
                ["See CHANGELOG.md for this release.", "### Removed\n- The v1 endpoint"],
                null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.BreakingChanges).IsEquivalentTo(["The v1 endpoint"])
            .Because("a release body that only points at the changelog must not hide the changelog's breaks");
        await Assert.That(result.Severity).IsEqualTo(Severity.Critical);
    }

    [Test]
    public async Task GenerateAsync_FirstNotesWithoutABreak_TakesOnlyTheBreaksOfTheNextNotesThatHaveSome()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "4.21.0", "5.0.1", [
            new VersionChangelog(
                "5.0.0",
                DateTime.UtcNow,
                [
                    "* feat: support promises",
                    "### Added\n- Promise support",
                    "### Added\n- Promises\n\n### Removed\n- The `app.del()` method",
                    "### Removed\n- `app.del`",
                ],
                null),
            new VersionChangelog("5.0.1", DateTime.UtcNow, ["### Fixed\n- A typo"], null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.BreakingChanges).IsEquivalentTo(["The `app.del()` method"]);
        await Assert.That(result.Metadata.NewFeatures).IsEquivalentTo(["feat: support promises"])
            .Because("every other kind of item still comes from one source, so nothing is listed twice");
        await Assert.That(result.Metadata.BreakingChangeVersions["The `app.del()` method"]).IsEqualTo("5.0.0");
        await Assert.That(result.Severity).IsEqualTo(Severity.Critical);
    }

    [Test]
    public async Task GenerateAsync_SameBreakInTwoVersions_IsTheOldestVersions()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.0.0", "1.2.0", [
            new VersionChangelog("1.1.0", DateTime.UtcNow, ["### Removed\n- The v1 endpoint"], null),
            new VersionChangelog("1.2.0", DateTime.UtcNow, ["### Removed\n- The v1 endpoint"], null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.BreakingChangeVersions["The v1 endpoint"]).IsEqualTo("1.1.0");
    }

    [Test]
    public async Task GenerateAsync_SameItemInTwoVersions_IsReportedOnce()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.0.0", "1.2.0", [
            new VersionChangelog("1.1.0", DateTime.UtcNow, ["### Removed\n- The v1 endpoint"], null),
            new VersionChangelog("1.2.0", DateTime.UtcNow, ["### Removed\n- The v1 endpoint"], null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.BreakingChanges).IsEquivalentTo(["The v1 endpoint"])
            .Because("a prerelease and its release often repeat the same notes");
    }

    [Test]
    public async Task GenerateAsync_OnlyStubNotes_ReportsNoItems()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.0.0", "1.1.0", [
            new VersionChangelog("1.1.0", DateTime.UtcNow, ["See CHANGELOG.md.", "Thanks to all contributors."], null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.BreakingChanges).IsEmpty();
        await Assert.That(result.Metadata.NewFeatures).IsEmpty();
        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    public async Task GenerateAsync_WithBreakingChangelog_ReturnsCriticalSeverity()
    {
        var request = CreateRequestWithChangelog("1.0.0", "2.0.0", "BREAKING CHANGE: Removed old API endpoint");

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(result.Metadata.BreakingChanges.Length).IsGreaterThanOrEqualTo(1);
    }

    [Test]
    public async Task GenerateAsync_MajorBumpWhoseNotesShowNoBreak_ReturnsMediumSeverity()
    {
        var request = CreateRequestWithChangelog("1.5.0", "2.0.0", "Added new features");

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium)
            .Because("the major release's notes were read and state no breaking change");
    }

    [Test]
    public async Task GenerateAsync_MajorBumpWithMigrationSteps_ReturnsHighSeverity()
    {
        var request = CreateRequestWithChangelog("1.5.0", "2.0.0", "### Migration\n- Rename the config file to app.json");

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High);
    }

    [Test]
    [Arguments("2.0.0", " ", "nobody could check 2.0.0 for breaking changes")]
    [Arguments("2.0.0-beta.1", "", "breaking changes are often listed only in a major's prereleases")]
    public async Task GenerateAsync_FirstReleaseOfTheMajorWithoutNotes_ReturnsHighSeverity(
        string version, string notes, string because)
    {
        var request = Request("1.5.0", "2.0.1", Version(version, notes), Version("v2.0.0", "- Faster startup"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High).Because(because);
    }

    [Test]
    [Arguments("2.0.0-beta.1", "only a prerelease of 2.0.0 was read, not 2.0.0 itself")]
    [Arguments("2.0.0.1", "a four-part version is not the first release of its major")]
    [Arguments("2.1.0", "the major's first release is not in the report")]
    public async Task GenerateAsync_MajorWithoutItsStableFirstRelease_ReturnsHighSeverity(string version, string because)
    {
        var request = Request("1.5.0", "2.1.0", Version(version, "- Faster startup"), Version("2.1.0", "- New option"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High).Because(because);
    }

    [Test]
    public async Task GenerateAsync_EveryCrossedMajorRead_ReturnsMediumSeverity()
    {
        var request = Request(
            "1.5.0",
            "3.1.0",
            Version("2.0.0", "- Faster startup"),
            Version("3.0.0-rc.1", "- Smaller bundle"),
            Version("3.0.0", "- Smaller bundle"),
            Version("3.1.0", "- New option"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    [Timeout(5_000)]
    public async Task GenerateAsync_HugeMajorJump_StopsAtTheFirstUnreleasedMajor(CancellationToken cancellationToken)
    {
        var request = Request("1.0.0", "2000000000.0.0", Version("2000000000.0.0", "- Faster startup"));

        var result = await _generator.GenerateAsync(request, cancellationToken);

        await Assert.That(result.Severity).IsEqualTo(Severity.High)
            .Because("a registry may publish any version number, so the crossed majors are not built up front");
    }

    [Test]
    public async Task GenerateAsync_MajorPatchWithoutNotes_ReturnsMediumSeverity()
    {
        var request = Request("1.5.0", "2.0.1", Version("2.0.0", "- Faster startup"), Version("2.0.1"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium)
            .Because("a patch release does not bring the major's breaking changes");
    }

    [Test]
    public async Task GenerateAsync_FirstReleasePastTheTarget_IsNotRequired()
    {
        var request = Request("1.5.0", "2.0.0", Version("2.0.0", "- Faster startup"), Version("3.0.0"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium)
            .Because("3.0.0 is past the upgrade's target");
    }

    [Test]
    public async Task GenerateAsync_VersionThatDoesNotParse_IsIgnored()
    {
        var request = Request("1.5.0", "2.0.0", Version("nightly-2.0", ""), Version("2.0.0", "- Faster startup"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    [Arguments("0.3.1", "0.4.0")]
    [Arguments("0.0.3", "0.0.4")]
    public async Task GenerateAsync_ZeroMajorBreakingBumpWhoseNotesShowNoBreak_ReturnsMediumSeverity(
        string fromVersion, string toVersion)
    {
        var request = CreateRequestWithChangelog(fromVersion, toVersion, "Added new features");

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    [Arguments("0.3.1", "0.4.0", "nobody could check 0.4.0 for breaking changes")]
    [Arguments("0.0.3", "0.0.4", "in 0.0.x every patch may break")]
    [Arguments("0.3.1", "0.4.0-beta.1", "only a prerelease of 0.4.0 was read")]
    public async Task GenerateAsync_ZeroMajorBreakingBumpNotRead_ReturnsHighSeverity(
        string fromVersion, string toVersion, string because)
    {
        var request = Request(fromVersion, toVersion, Version(toVersion));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High).Because(because);
    }

    [Test]
    public async Task GenerateAsync_ZeroMajorBreakingBumpWithMigrationSteps_ReturnsHighSeverity()
    {
        var request = CreateRequestWithChangelog("0.3.1", "0.4.0", "### Migration\n- Rename the config file to app.json");

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High);
    }

    [Test]
    public async Task GenerateAsync_EveryCrossedLineReadIntoTheFirstMajor_ReturnsMediumSeverity()
    {
        var request = Request(
            "0.8.2",
            "1.1.0",
            Version("0.8.5"),
            Version("0.9.0", "- Faster startup"),
            Version("0.9.1"),
            Version("1.0.0", "- Stable API"),
            Version("1.1.0", "- New option"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    [Arguments("0.9.0", "", "nobody could check 0.9.0 for breaking changes")]
    [Arguments("0.9.1", "- Fix", "0.9.x is in the report but its first release is not")]
    [Arguments("0.9.0-rc.1", "- Fix", "only a prerelease of 0.9.0 was read")]
    public async Task GenerateAsync_CrossedZeroMajorLineNotRead_ReturnsHighSeverity(
        string version, string notes, string because)
    {
        var request = Request(
            "0.8.2",
            "1.1.0",
            Version(version, notes),
            Version("1.0.0", "- Stable API"),
            Version("1.1.0", "- New option"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High).Because(because);
    }

    [Test]
    public async Task GenerateAsync_EveryCrossedZeroZeroLineRead_ReturnsMediumSeverity()
    {
        var request = Request(
            "0.0.3",
            "0.2.0",
            Version("0.0.4", "- Faster startup"),
            Version("0.1.0", "- New option"),
            Version("0.2.0", "- Smaller bundle"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    public async Task GenerateAsync_SeveralZeroMajorLinesOneUnread_ReturnsHighSeverity()
    {
        var request = Request("0.3.0", "0.5.0", Version("0.4.0", " "), Version("0.5.0", "- New option"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High);
    }

    [Test]
    public async Task GenerateAsync_ZeroMajorPrereleaseWithoutNotes_ReturnsHighSeverity()
    {
        var request = Request("0.3.1", "0.4.0", Version("0.4.0-beta.1", ""), Version("0.4.0", "- New option"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High)
            .Because("breaking changes are often listed only in a line's prereleases");
    }

    [Test]
    public async Task GenerateAsync_ZeroMajorLineMissingFromTheReport_IsNotRequired()
    {
        var request = Request("0.3.1", "0.5.0", Version("0.5.0", "- New option"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium)
            .Because("below 1.0 the lines that exist are not known, so only lines with a version in the report count");
    }

    [Test]
    public async Task GenerateAsync_WithMinorVersionBump_ReturnsMediumSeverity()
    {
        var request = CreateRequestWithChangelog("1.2.0", "1.3.0", "Added feature");

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    [Arguments("1.2.0", "1.2.1")]
    [Arguments("0.3.1", "0.3.2")]
    public async Task GenerateAsync_WithPatchVersionBump_ReturnsLowSeverity(string fromVersion, string toVersion)
    {
        var request = CreateRequestWithChangelog(fromVersion, toVersion, "Fixed bug");

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Severity).IsEqualTo(Severity.Low);
    }

    [Test]
    public async Task GenerateAsync_WithEmptyChangelog_ReturnsEmptyArrays()
    {
        var request = CreateRequestWithChangelog("1.0.0", "1.0.1", "");

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Metadata.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task GenerateAsync_WithNoChangelogSources_HandlesGracefully()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.0.0", "1.1.0", [new("1.1.0", DateTime.UtcNow, [], null)]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Metadata.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task GenerateAsync_BreaksOnlyInPrereleaseNotes_AreListedUnderTheStableVersionWithThePrerelease()
    {
        var stable = Version("2.0.0", "- Added a browser build") with
        {
            Prereleases =
            [
                new("2.0.0-alpha.1", ["### Removed\n- The old parser"]),
                new("2.0.0-rc.1", ["### Removed\n- The old parser\n- Node 10 support\n### Added\n- A CLI"]),
            ],
        };

        var result = await _generator.GenerateAsync(Request("1.5.0", "2.0.0", stable), CancellationToken.None);

        string[] breaks = ["The old parser (from 2.0.0-alpha.1)", "Node 10 support (from 2.0.0-rc.1)"];
        await Assert.That(result.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(result.Metadata.BreakingChanges).IsEquivalentTo(breaks);
        await Assert.That(result.Metadata.BreakingChangeVersions.Keys).IsEquivalentTo(breaks);
        await Assert.That(result.Metadata.BreakingChangeVersions.Values.Distinct()).IsEquivalentTo(["2.0.0"]);
        await Assert.That(result.Metadata.NewFeatures).IsEquivalentTo(["Added a browser build"])
            .Because("prerelease notes are read only for breaking changes");
        await Assert.That(result.Metadata.Versions.Select(v => v.Version)).IsEquivalentTo(["2.0.0"]);
    }

    [Test]
    public async Task GenerateAsync_UnknownStartingVersion_ReturnsMediumSeverity()
    {
        var request = Request("unknown", "2.0.0", Version("2.0.0", "- Faster startup"));

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    public async Task GenerateAsync_StableNotesListABreak_LeavesPrereleaseBreaksOut()
    {
        var stable = Version("2.0.0", "### Removed\n- The old parser") with
        {
            Prereleases = [new("2.0.0-rc.1", ["### Removed\n- Node 10 support"])],
        };

        var result = await _generator.GenerateAsync(Request("1.5.0", "2.0.0", stable), CancellationToken.None);

        await Assert.That(result.Metadata.BreakingChanges).IsEquivalentTo(["The old parser"]);
    }

    [Test]
    public async Task GenerateAsync_PrereleaseNotesNobodyCouldRead_KeepAMajorBumpHigh()
    {
        var request = Request("1.5.0", "2.0.0", Version("2.0.0", "- Faster startup")) with { HasUnreadPrereleaseNotes = true };

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High);
    }

    private static ReportRequest Request(string fromVersion, string toVersion, params VersionChangelog[] versions) =>
        new("Test", NpmEcosystem.Key, fromVersion, toVersion, versions);

    private static VersionChangelog Version(string version, params string[] notes) =>
        new(version, DateTime.UtcNow, notes, null);

    private static ReportRequest CreateRequestWithChangelog(string fromVersion, string toVersion, string changelogText)
    {
        return new ReportRequest(
            "Test", NpmEcosystem.Key, fromVersion, toVersion, [new(toVersion, DateTime.UtcNow, [changelogText], null)]);
    }
}
