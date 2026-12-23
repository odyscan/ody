using Odyssey.Abstractions.Advisories;
using Odyssey.Reporting.Digest;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Tests.Digest;

public sealed class ReportDigestTests
{
    private const string NoSource = "no source configured";

    private static DigestVersion Plain(int minor) => new($"1.{minor}.0", [], NoSource);

    private static DigestVersion WithNotes(int minor, string notes) => new($"1.{minor}.0", [notes], string.Empty);

    private static ChangeReportMetadata Metadata(
        string[]? breaking = null, string[]? deprecations = null, string[]? compatibility = null) =>
        new(breaking ?? [], deprecations ?? [], ["Add a feature"], ["Run the migration"])
        {
            CompatibilityNotes = compatibility ?? [],
        };

    private static SecurityAdvisory Advisory(int n) =>
        new($"GHSA-{n}", "high", null, "A flaw", "1.5.0", "https://example.test/advisory");

    [Test]
    public async Task Build_EachChange_CarriesTheVersionThatBroughtIt()
    {
        var versions = Enumerable.Range(0, 200).Select(Plain).ToArray();
        versions[10] = WithNotes(10, "### Breaking Changes\n- Drop the old API");
        versions[150] = WithNotes(150, "### Breaking Changes\n- Rename the client");
        versions[100] = WithNotes(100, "### Deprecated\n- The sync methods");

        var digest = ReportDigest.Build(
            Metadata(["Drop the old API", "Rename the client"], ["The sync methods"]), versions, [], "1.199.0");

        await Assert.That(digest.BreakingChanges).IsEquivalentTo(
            [new DigestEntry("1.150.0", "Rename the client"), new DigestEntry("1.10.0", "Drop the old API")],
            TUnit.Assertions.Enums.CollectionOrdering.Matching).Because("the newest version comes first");
        await Assert.That(digest.Deprecations).IsEquivalentTo([new DigestEntry("1.100.0", "The sync methods")]);
    }

    [Test]
    public async Task Build_BreakTheKeptNotesDoNotState_IsOnTheVersionTheReportRecorded()
    {
        var metadata = Metadata(["Drop the old API"]) with
        {
            BreakingChangeVersions = new Dictionary<string, string> { ["Drop the old API"] = "1.1.0" },
        };

        var digest = ReportDigest.Build(metadata, [WithNotes(1, "- Added a feature"), Plain(2)], [], "1.2.0");

        await Assert.That(digest.BreakingChanges).IsEquivalentTo([new DigestEntry("1.1.0", "Drop the old API")])
            .Because("a report keeps one source's notes per version, and the break came from another");
    }

    [Test]
    public async Task Build_ChangeNoVersionStates_IsTheTargetVersions()
    {
        var digest = ReportDigest.Build(
            Metadata(["The minimum Node version rose to 20"], compatibility: ["Needs Node 20"]),
            [Plain(1), Plain(2)], [], "1.2.0");

        await Assert.That(digest.BreakingChanges).IsEquivalentTo([new DigestEntry("1.2.0", "The minimum Node version rose to 20")])
            .Because("registry metadata compares the two ends, so its changes come with the target");
        await Assert.That(digest.CompatibilityNotes).IsEquivalentTo([new DigestEntry("1.2.0", "Needs Node 20")]);
    }

    [Test]
    public async Task Build_MoreChangesThanRoom_KeepsEveryAdvisoryAndCountsTheRest()
    {
        var breaking = Enumerable.Range(0, 100).Select(n => $"Breaking {n}").ToArray();

        var digest = ReportDigest.Build(
            Metadata(breaking, ["Deprecated thing"]), [Plain(1)], [Advisory(1), Advisory(2), Advisory(3)], "1.1.0");

        await Assert.That(digest.Advisories.Count).IsEqualTo(3);
        await Assert.That(digest.BreakingChanges.Count).IsEqualTo(ReportDigest.MaxEntries - 3);
        await Assert.That(digest.MoreBreakingChanges).IsEqualTo(100 - (ReportDigest.MaxEntries - 3));
        await Assert.That(digest.Deprecations).IsEmpty();
        await Assert.That(digest.MoreDeprecations).IsEqualTo(1);
    }

    [Test]
    public async Task Build_SameTextDeprecatedThenBroken_PutsTheBreakingChangeOnTheVersionThatBrokeIt()
    {
        DigestVersion[] versions =
        [
            WithNotes(1, "### Deprecated\n- The sync methods"),
            WithNotes(2, "### Breaking Changes\n- The sync methods"),
        ];

        var digest = ReportDigest.Build(Metadata(["The sync methods"], ["The sync methods"]), versions, [], "1.2.0");

        await Assert.That(digest.BreakingChanges).IsEquivalentTo([new DigestEntry("1.2.0", "The sync methods")]);
        await Assert.That(digest.Deprecations).IsEquivalentTo([new DigestEntry("1.1.0", "The sync methods")]);
    }

    [Test]
    public async Task Build_ChangeStatedTwice_IsTheOldestVersions()
    {
        DigestVersion[] versions =
        [
            WithNotes(1, "### Breaking Changes\n- Drop the old API"),
            WithNotes(2, "### Breaking Changes\n- Drop the old API"),
        ];

        var digest = ReportDigest.Build(Metadata(["Drop the old API"]), versions, [], "1.2.0");

        await Assert.That(digest.BreakingChanges).IsEquivalentTo([new DigestEntry("1.1.0", "Drop the old API")]);
    }

    [Test]
    [Arguments(ReportDigest.MaxEntries - 1, 0)]
    [Arguments(ReportDigest.MaxEntries, 0)]
    [Arguments(ReportDigest.MaxEntries + 1, 1)]
    public async Task Build_AtTheEntryLimit_CountsOnlyWhatDoesNotFit(int changes, int more)
    {
        var breaking = Enumerable.Range(0, changes).Select(n => $"Breaking {n}").ToArray();

        var digest = ReportDigest.Build(Metadata(breaking), [Plain(1)], [], "1.1.0");

        await Assert.That(digest.BreakingChanges.Count).IsEqualTo(changes - more);
        await Assert.That(digest.MoreBreakingChanges).IsEqualTo(more);
    }

    [Test]
    public async Task Build_MoreAdvisoriesThanRoom_KeepsThemAllAndCountsEveryChange()
    {
        var advisories = Enumerable.Range(0, ReportDigest.MaxEntries + 2).Select(Advisory).ToArray();

        var digest = ReportDigest.Build(Metadata(["Gone"], ["Old"], ["Needs Node 20"]), [Plain(1)], advisories, "1.1.0");

        await Assert.That(digest.Advisories.Count).IsEqualTo(ReportDigest.MaxEntries + 2);
        await Assert.That(digest.MoreChanges).IsEqualTo(3);
    }

    [Test]
    public async Task Build_RoomLeftAfterBreakingChanges_GoesToDeprecationsThenCompatibilityNotes()
    {
        var breaking = Enumerable.Range(0, ReportDigest.MaxEntries - 2).Select(n => $"Breaking {n}").ToArray();

        var digest = ReportDigest.Build(
            Metadata(breaking, ["Old one", "Old two"], ["Needs Node 20"]), [Plain(1)], [], "1.1.0");

        await Assert.That(digest.Deprecations.Count).IsEqualTo(2);
        await Assert.That(digest.CompatibilityNotes).IsEmpty();
        await Assert.That(digest.MoreCompatibilityNotes).IsEqualTo(1);
    }

    [Test]
    public async Task Build_VersionWithoutNotesOrReason_SaysNoReasonWasRecorded()
    {
        var digest = ReportDigest.Build(Metadata(), [new DigestVersion("1.1.0", [], string.Empty)], [], "1.1.0");

        await Assert.That(digest.NotesGaps).IsEquivalentTo([new NotesGapCount(ReportDigest.NoReasonRecorded, 1)]);
    }

    [Test]
    public async Task Build_CountsTheVersionsAndWhyNotesAreMissing()
    {
        DigestVersion[] versions =
        [
            WithNotes(1, "- Fix a bug"),
            Plain(2),
            Plain(3),
            new("1.4.0", [], "the source had no entry"),
            new("1.5.0", ["  "], NoSource),
        ];

        var digest = ReportDigest.Build(Metadata(), versions, [], "1.5.0");

        await Assert.That(digest.Versions).IsEqualTo(5);
        await Assert.That(digest.VersionsWithNotes).IsEqualTo(1);
        await Assert.That(digest.NotesGaps).IsEquivalentTo(
            [new NotesGapCount(NoSource, 3), new NotesGapCount("the source had no entry", 1)],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(digest.NewFeatures).IsEqualTo(1);
        await Assert.That(digest.MigrationSteps).IsEqualTo(1);
    }
}
