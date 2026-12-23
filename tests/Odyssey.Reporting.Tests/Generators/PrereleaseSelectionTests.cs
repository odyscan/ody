using Odyssey.Npm;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;
using TUnit.Assertions.Enums;

namespace Odyssey.Reporting.Tests.Generators;

public sealed class PrereleaseSelectionTests
{
    private const string NoBreak = "- Faster startup";
    private const string Break = "### Removed\n- The old parser";

    [Test]
    [Arguments("1.5.0", "2.0.0", "2.0.0-rc.1", "the first stable version of the major crossed")]
    [Arguments("0.3.9", "0.4.0", "0.4.0-beta.1", "below 1.0 each minor is a release line")]
    [Arguments("1.5.0", "2.0.1", "2.0.0-rc.1", "2.0.0 was skipped or withdrawn, so 2.0.1 stands in for it")]
    [Arguments("1.5.0", "v2.0.0", "v2.0.0-rc.1", "a v prefix is part of the spelling, not of the version")]
    public async Task ByStableVersion_FirstStableVersionWithoutABreak_GetsThePrereleasesBeforeIt(
        string from, string stable, string prerelease, string because)
    {
        var picked = PrereleaseSelection.ByStableVersion(Request(from, (stable, NoBreak)), [prerelease]);

        await Assert.That(picked.Keys).IsEquivalentTo([stable]).Because(because);
        await Assert.That(picked[stable]).IsEquivalentTo([prerelease]);
    }

    [Test]
    [Arguments("1.5.0", "2.0.0", Break, "2.0.0-rc.1", "its own notes list a break")]
    [Arguments("2.0.0", "2.1.0", NoBreak, "2.1.0-rc.1", "no release line is crossed")]
    [Arguments("1.5.0", "2.0.0", NoBreak, "2.1.0-rc.1", "the prerelease leads to a later version")]
    [Arguments("1.5.0", "2.0.0", NoBreak, "1.6.0-rc.1", "the prerelease is on the line the upgrade starts from")]
    [Arguments("unknown", "2.0.0", NoBreak, "2.0.0-rc.1", "nobody knows which lines are crossed")]
    [Arguments("1.5.0", "2.0.0", NoBreak, "nightly", "it does not parse")]
    public async Task ByStableVersion_NothingToRead_IsEmpty(
        string from, string to, string notes, string prerelease, string because)
    {
        var picked = PrereleaseSelection.ByStableVersion(Request(from, (to, notes)), [prerelease]);

        await Assert.That(picked).IsEmpty().Because(because);
    }

    [Test]
    public async Task ByStableVersion_SeveralLines_ReadsOnlyTheFirstStableVersionOfEach()
    {
        var request = Request("1.5.0", ("2.0.0", NoBreak), ("2.1.0", NoBreak), ("3.0.0", Break), ("4.0.0", NoBreak));

        var picked = PrereleaseSelection.ByStableVersion(
            request, ["2.0.0-rc.1", "2.1.0-rc.1", "3.0.0-rc.1", "4.0.0-rc.1"]);

        await Assert.That(picked.Keys).IsEquivalentTo(["2.0.0", "4.0.0"]);
        await Assert.That(picked["2.0.0"]).IsEquivalentTo(["2.0.0-rc.1"]);
    }

    [Test]
    public async Task ByStableVersion_ManyPrereleases_KeepsTheNewestFiftyOldestFirst()
    {
        var newestFirst = Enumerable.Range(1, 60).Reverse().Select(n => $"2.0.0-beta.{n}");

        var picked = PrereleaseSelection.ByStableVersion(Request("1.5.0", ("2.0.0", NoBreak)), newestFirst);

        await Assert.That(picked["2.0.0"])
            .IsEquivalentTo(Enumerable.Range(11, 50).Select(n => $"2.0.0-beta.{n}"), CollectionOrdering.Matching);
    }

    private static ReportRequest Request(string from, params (string Version, string Notes)[] versions) =>
        new("Test", NpmEcosystem.Key, from, versions[^1].Version,
            [.. versions.Select(v => new VersionChangelog(v.Version, DateTime.UtcNow, [v.Notes], null))]);
}
