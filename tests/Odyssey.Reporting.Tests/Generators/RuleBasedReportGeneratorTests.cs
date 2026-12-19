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
    public async Task GenerateAsync_MajorReleaseWithoutNotes_ReturnsHighSeverity()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.5.0", "2.0.1", [
            new VersionChangelog("2.0.0", DateTime.UtcNow, [" "], null),
            new VersionChangelog("2.0.1", DateTime.UtcNow, ["- Fixed a typo"], null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High)
            .Because("nobody could check 2.0.0 for breaking changes");
    }

    [Test]
    public async Task GenerateAsync_MajorPrereleaseWithoutNotes_ReturnsHighSeverity()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.5.0", "2.0.0", [
            new VersionChangelog("2.0.0-beta.1", DateTime.UtcNow, [], null),
            new VersionChangelog("v2.0.0", DateTime.UtcNow, ["- Faster startup"], null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High)
            .Because("breaking changes are often listed only in a major's prereleases");
    }

    [Test]
    public async Task GenerateAsync_MajorLineWithNoFirstReleaseInRange_ReturnsHighSeverity()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.5.0", "3.1.0", [
            new VersionChangelog("2.0.0", DateTime.UtcNow, ["- Faster startup"], null),
            new VersionChangelog("3.1.0", DateTime.UtcNow, ["- New option"], null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.High)
            .Because("3.0.0's notes were never read");
    }

    [Test]
    public async Task GenerateAsync_MajorPatchWithoutNotes_ReturnsMediumSeverity()
    {
        var request = new ReportRequest("Test", NpmEcosystem.Key, "1.5.0", "2.0.1", [
            new VersionChangelog("2.0.0", DateTime.UtcNow, ["- Faster startup"], null),
            new VersionChangelog("2.0.1", DateTime.UtcNow, [], null)
        ]);

        var result = await _generator.GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Severity).IsEqualTo(Severity.Medium)
            .Because("a patch release does not bring the major's breaking changes");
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
    public async Task GenerateAsync_WithPatchVersionBump_ReturnsLowSeverity()
    {
        var request = CreateRequestWithChangelog("1.2.0", "1.2.1", "Fixed bug");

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

    private static ReportRequest CreateRequestWithChangelog(string fromVersion, string toVersion, string changelogText)
    {
        return new ReportRequest(
            "Test", NpmEcosystem.Key, fromVersion, toVersion, [new(toVersion, DateTime.UtcNow, [changelogText], null)]);
    }
}
