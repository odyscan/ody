using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;

namespace Odyssey.NuGet.Tests.Scanner;

public sealed partial class NuGetVersionMetadataComparerTests
{
    private const string NetStandardDropped =
        "No longer supports these target frameworks: net5.0, netstandard2.0. Supported now: net8.0.";

    [Test]
    public async Task Compare_FrameworksDroppedInAMajorUpgrade_IsBreaking()
    {
        var result = Compare(Targets("net5.0", "netstandard2.0", "net8.0"), Targets("net8.0"));

        await Assert.That(result.BreakingChanges).IsEquivalentTo([NetStandardDropped]);
        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task Compare_FrameworksDroppedInAMinorUpgrade_IsANote()
    {
        var result = _comparer.Compare(
            new VersionMetadata("1.0.0", Targets("net5.0", "netstandard2.0", "net8.0")),
            new VersionMetadata("1.1.0", Targets("net8.0")));

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.CompatibilityNotes).IsEquivalentTo([NetStandardDropped]);
    }

    [Test]
    [Arguments("net5.0,net7.0,netstandard2.1", "net6.0,netstandard2.0")]
    [Arguments("net8.0", "any")]
    [Arguments("net8.0", "")]
    [Arguments("", "net8.0")]
    [Arguments("any", "net8.0")]
    [Arguments("portable-net45+win8", "net8.0,net462")]
    public async Task Compare_EveryKnownFrameworkStillCovered_StatesNothing(string baseline, string target)
    {
        var result = Compare(Targets(baseline.Split(',')), Targets(target.Split(',')));

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task Compare_DependencyMajorsRise_NotesThemOnceAcrossFrameworks()
    {
        var baseline = Needs(("net8.0", "Core", "[3.7.0, )"), ("net462", "Core", "[3.7.0, )"), ("net8.0", "Early", "[0.4.1, )"), ("net8.0", "Same", "[2.0.0, )"));
        var target = Needs(("net8.0", "Core", "[4.0.0, )"), ("net462", "Core", "[4.0.0, )"), ("net8.0", "Early", "[0.5.0, )"), ("net8.0", "Same", "[2.9.0, )"));

        var result = Compare(baseline, target);

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(
            ["Needs a new major (or 0.x minor) version of these dependencies: Core 4.0.0 (was 3.7.0), Early 0.5.0 (was 0.4.1)."]);
    }

    [Test]
    public async Task Compare_DependencyMajorDiffersOnlyBetweenFrameworks_StatesNothing()
    {
        var result = Compare(
            Needs(("net8.0", "Core", "[8.0.0, )"), ("net6.0", "Core", "[6.0.0, )")), Needs(("net8.0", "Core", "[8.0.0, )")));

        await Assert.That(result.CompatibilityNotes.Where(note => note.Contains("dependencies", StringComparison.Ordinal))).IsEmpty();
    }

    [Test]
    public async Task Compare_DependencyIdCasedDifferently_IsTheSamePackage()
    {
        var result = Compare(Needs(("net8.0", "newtonsoft.json", "[12.0.0, )")), Needs(("net8.0", "Newtonsoft.Json", "[13.0.0, )")));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(
            ["Needs a new major (or 0.x minor) version of these dependencies: Newtonsoft.Json 13.0.0 (was 12.0.0)."]);
    }

    [Test]
    public async Task Compare_TargetFrameworkIsNew_ComparesDependenciesWithTheNearestOne()
    {
        var result = Compare(
            Needs(("netstandard2.0", "Core", "[2.0.0, )"), ("net8.0", "Core", "[9.0.0, )")), Needs(("net10.0", "Core", "[10.0.0, )")));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(
            ["Needs a new major (or 0.x minor) version of these dependencies: Core 10.0.0 (was 9.0.0)."]);
    }

    [Test]
    public async Task Compare_NoBaselineFrameworkFitsTheNewOne_StatesNoDependency()
    {
        var result = Compare(Needs(("net8.0", "Core", "[8.0.0, )")), Needs(("net462", "Core", "[9.0.0, )")));

        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task Compare_DependencyHadAnotherVersionPerFramework_ListsItOnceWithTheLowest()
    {
        var result = Compare(
            Needs(("net8.0", "Core", "[6.0.0, )"), ("net462", "Core", "[5.0.0, )")),
            Needs(("net8.0", "Core", "[10.0.0, )"), ("net462", "Core", "[10.0.0, )")));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(
            ["Needs a new major (or 0.x minor) version of these dependencies: Core 10.0.0 (was 5.0.0)."]);
    }

    [Test]
    public async Task Compare_UnreadableDependencies_StatesNothing()
    {
        var readable = Needs(("net8.0", "Core", "[1.0.0, )"));
        var notAList = new JsonObject { ["nuget"] = new JsonObject { ["dependencies"] = new JsonObject { ["net8.0"] = "Core" } } };

        await Assert.That(Compare(readable, Needs(("net8.0", "Core", "not a range"))).CompatibilityNotes).IsEmpty();
        await Assert.That(Compare(notAList, readable).CompatibilityNotes).IsEmpty();
    }

    private static JsonObject Targets(params string[] frameworks) =>
        new()
        {
            ["nuget"] = new JsonObject
            {
                ["targetFrameworks"] = new JsonArray([.. frameworks.Select(framework => JsonValue.Create(framework))]),
            },
        };

    private static JsonObject Needs(params (string Framework, string Id, string Range)[] dependencies) =>
        new()
        {
            ["nuget"] = new JsonObject
            {
                ["dependencies"] = new JsonObject(dependencies.GroupBy(d => d.Framework).Select(group =>
                    KeyValuePair.Create<string, JsonNode?>(group.Key, new JsonArray([.. group.Select(d =>
                        new JsonObject { ["id"] = d.Id, ["versionRange"] = d.Range })])))),
            },
        };
}
