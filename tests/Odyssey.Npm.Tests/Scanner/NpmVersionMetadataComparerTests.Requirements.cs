using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;

namespace Odyssey.Npm.Tests.Scanner;

public sealed partial class NpmVersionMetadataComparerTests
{
    [Test]
    [Arguments("1.0.0", "2.0.0")]
    [Arguments("1.0.0", "1.1.0")]
    public async Task Compare_ImportPathsRemoved_IsBreakingInAnyUpgrade(string from, string to)
    {
        var result = _comparer.Compare(
            new VersionMetadata(from, Full(importPaths: [".", "./react", "./rsc", "./package.json", "./rsc/package.json"])),
            new VersionMetadata(to, Full(importPaths: ["."])));

        await Assert.That(result.BreakingChanges).IsEquivalentTo(
            ["Removes these import paths from the package's \"exports\" map: ./react, ./rsc."]);
    }

    [Test]
    [Arguments("./types/*", "./*")]
    [Arguments("./locale/*", "./locale/en")]
    [Arguments("./lib/", "./lib/*")]
    [Arguments("./a", "./a")]
    [Arguments("./features/x.js", "./features/*.js")]
    [Arguments("./features/*.js", "./features/*")]
    public async Task Compare_ImportPathStillCovered_StatesNothing(string baseline, string target)
    {
        var result = Compare(Full(importPaths: [".", baseline]), Full(importPaths: [".", target]));

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Compare_ImportPathPatternWithNothingLeftUnderIt_IsBreaking()
    {
        var result = Compare(Full(importPaths: [".", "./types/*"]), Full(importPaths: [".", "./dist/*"]));

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("./f/*.js", "./f/*.css")]
    [Arguments("./f/*.js", "./f/a.css")]
    [Arguments("./internal/a", "./*,!./internal/*")]
    [Arguments("./internal/*", "./*,!./internal/*")]
    [Arguments("./internal/a", "./internal/*,!./internal/a")]
    public async Task Compare_ImportPathNoLongerExported_IsBreaking(string baseline, string target)
    {
        var result = Compare(Full(importPaths: [".", baseline]), Full(importPaths: [".", .. target.Split(',')]));

        await Assert.That(result.BreakingChanges).IsEquivalentTo(
            [$"Removes these import paths from the package's \"exports\" map: {baseline}."]);
    }

    [Test]
    [Arguments("./internal/a", "./*,!./internal/*,./internal/a")]
    [Arguments("./internal/ok/*", "!./internal/*,./internal/ok/*")]
    [Arguments("./other", "./*,!./internal/*")]
    [Arguments("!./internal/*", "./other")]
    public async Task Compare_BlockedPathsDoNotReachTheImportPath_StatesNothing(string baseline, string target)
    {
        var result = Compare(Full(importPaths: [".", baseline]), Full(importPaths: [".", .. target.Split(',')]));

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Compare_ManyImportPathsRemoved_NamesTwentyAndCountsTheRest()
    {
        string[] removed = [.. Enumerable.Range(0, 23).Select(i => $"./{i}")];

        var result = Compare(Full(importPaths: [".", .. removed]), Full(importPaths: ["."]));

        await Assert.That(result.BreakingChanges.Single()).EndsWith("./19 and 3 more.");
    }

    [Test]
    public async Task Compare_ExportsMapGone_StatesNothing()
    {
        var result = Compare(Full(importPaths: [".", "./react"]), Full());

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Compare_TargetImportPathsOverTheLimit_StatesNothing()
    {
        var result = Compare(Full(importPaths: [".", "./react"]), Full(importPaths: []));

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Compare_FirstExportsMap_IsANote()
    {
        var result = Compare(Full(), Full(importPaths: ["."]));

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(
            ["2.0.0 has an \"exports\" map now, so files the map does not list can no longer be imported."]);
    }

    [Test]
    [Arguments(">=18.18.0", ">=20.9.0")]
    [Arguments("^18.19.1 || ^20.11.1 || >=22.0.0", "^20.19.0 || ^22.12.0 || >=24.0.0")]
    [Arguments(">= 0.10.0", ">= 18")]
    [Arguments("*", "18.x")]
    [Arguments("14 - 18", "16 - 20")]
    [Arguments(">=18", ">18")]
    [Arguments(">=18.1", ">18.1")]
    [Arguments(">=18.1.2", ">18.1.2")]
    public async Task Compare_NodeMinimumRises_IsBreakingInAMajorUpgradeAndElseANote(string from, string to)
    {
        var expected = $"Needs Node.js {to} (was {from}).";
        var baseline = new VersionMetadata("1.0.0", WithNode(from));

        var major = _comparer.Compare(baseline, new VersionMetadata("2.0.0", WithNode(to)));
        var minor = _comparer.Compare(baseline, new VersionMetadata("1.1.0", WithNode(to)));

        await Assert.That(major.BreakingChanges).IsEquivalentTo([expected]);
        await Assert.That(minor.BreakingChanges).IsEmpty();
        await Assert.That(minor.CompatibilityNotes).IsEquivalentTo([expected]);
    }

    [Test]
    public async Task Compare_FirstNodeMinimum_IsBreaking()
    {
        var result = Compare(WithNode(null), WithNode(">=22"));

        await Assert.That(result.BreakingChanges).IsEquivalentTo(["Needs Node.js >=22 (none stated before)."]);
    }

    [Test]
    public async Task Compare_UnreadableNodeRangeBefore_StatesNothing()
    {
        var notAMap = Full();
        notAMap["npm"]!["engines"] = new JsonArray();
        var notAString = Full();
        notAString["npm"]!["engines"] = new JsonObject { ["node"] = new JsonArray() };

        await Assert.That(Compare(notAMap, WithNode(">=22")).BreakingChanges).IsEmpty();
        await Assert.That(Compare(notAString, WithNode(">=22")).BreakingChanges).IsEmpty();
    }

    [Test]
    [Arguments("^18.0.0 || >=20.0.0", "^18.0.0 || ^20.0.0 || >=22.0.0")]
    [Arguments(">=20", ">=18")]
    [Arguments(">=18", null)]
    [Arguments(null, "*")]
    [Arguments(">18", ">=19")]
    [Arguments(">=18", "lts/hydrogen")]
    [Arguments("<20", "<22")]
    public async Task Compare_NodeMinimumDoesNotRise_StatesNothing(string? from, string? to)
    {
        var result = Compare(WithNode(from), WithNode(to));

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task Compare_ZeroMinorUpgrade_CountsAsMajor()
    {
        var result = _comparer.Compare(
            new VersionMetadata("0.4.0", WithNode(">=18")), new VersionMetadata("0.5.0", WithNode(">=20")));

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("^18 || ^19", "^19")]
    [Arguments("19.0.0", "20.0.0")]
    [Arguments(">=16", ">=18")]
    [Arguments("*", "^4.0.0")]
    [Arguments("<19", "^18")]
    [Arguments(">=0.14", ">=1.0.0")]
    [Arguments("0.x", "^1.0.0")]
    public async Task Compare_PeerDropsAMajorItAccepted_IsBreaking(string from, string to)
    {
        var result = Compare(WithPeer(from), WithPeer(to));

        await Assert.That(result.BreakingChanges).IsEquivalentTo(
            [$"Drops a major version of these peer dependencies: react {to} (was {from})."]);
    }

    [Test]
    [Arguments("^3.0.0", "^3.25.76 || ^4")]
    [Arguments("^18.2.0 || 19.0.0-rc-65a56d0e", "^18.2.0")]
    [Arguments(">=18", "^18 || ^19")]
    [Arguments("^5.4.0", "^5.16.0")]
    [Arguments("workspace:*", "^2")]
    [Arguments("*", ">=1.0.0")]
    [Arguments("<2", "^1.0.0")]
    [Arguments("^18", null)]
    [Arguments(null, "^18")]
    public async Task Compare_PeerKeepsItsMajors_StatesNothing(string? from, string? to)
    {
        var result = Compare(WithPeer(from), WithPeer(to));

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    private static JsonObject WithNode(string? range) => With("engines", "node", range);

    private static JsonObject WithPeer(string? range) => With("peerDependencies", "react", range);

    private static JsonObject With(string field, string name, string? range)
    {
        var bag = Full();
        bag["npm"]![field] = range is null ? null : new JsonObject { [name] = range };
        return bag;
    }
}
