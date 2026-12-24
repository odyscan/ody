using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;
using Odyssey.Npm.Scanner;

namespace Odyssey.Npm.Tests.Scanner;

public sealed partial class NpmVersionMetadataComparerTests
{
    private readonly NpmVersionMetadataComparer _comparer = new();

    [Test]
    public async Task Compare_NoModuleTypeToModule_ListsTheSwitchAsBreaking()
    {
        var result = Compare(Full(), Full(moduleType: "module"));

        await Assert.That(result.BreakingChanges).IsEquivalentTo(
            ["Switches from CommonJS to ES modules (\"type\": \"module\"); require() of this package fails."]);
    }

    [Test]
    public async Task Compare_CommonJsToModule_ListsTheSwitchAsBreaking()
    {
        var result = Compare(Full(moduleType: "commonjs"), Full(moduleType: "module"));

        await Assert.That(result.BreakingChanges).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Compare_ModuleToModule_ListsNothing()
    {
        var result = Compare(Full(moduleType: "module"), Full(moduleType: "module"));

        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Compare_BaselineHoldsOnlyARestatedDeprecation_ComparesNothing()
    {
        var restatedOnly = new JsonObject
        {
            ["npm"] = new JsonObject { ["isDeprecated"] = false, ["deprecationMessage"] = null },
        };

        var result = Compare(restatedOnly, Full(moduleType: "module", license: "ISC", hasTypes: false));

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.LicenseChange).IsNull();
        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task DeprecationNote_RestatedDeprecationOnly_StatesIt()
    {
        var restatedOnly = new JsonObject
        {
            ["npm"] = new JsonObject { ["isDeprecated"] = true, ["deprecationMessage"] = "Use v3" },
        };

        await Assert.That(_comparer.DeprecationNote(new VersionMetadata("1.0.0", restatedOnly)))
            .IsEqualTo("1.0.0 is deprecated by its registry: Use v3");
    }

    [Test]
    public async Task DeprecationNote_NotDeprecated_IsNull()
    {
        await Assert.That(_comparer.DeprecationNote(new VersionMetadata("1.0.0", Full()))).IsNull();
        await Assert.That(_comparer.DeprecationNote(new VersionMetadata("1.0.0", null))).IsNull();
    }

    [Test]
    public async Task Compare_NoBaselineMetadata_StillNotesADeprecatedTarget()
    {
        var result = Compare(null, Full(moduleType: "module", deprecated: "Use v3"));

        await Assert.That(result.BreakingChanges).IsEmpty();
        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(["2.0.0 is deprecated by its registry: Use v3"]);
    }

    [Test]
    public async Task Compare_DeprecatedTargetWithoutMessage_EndsTheNoteAtRegistry()
    {
        var result = Compare(Full(), Full(deprecated: ""));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(["2.0.0 is deprecated by its registry."]);
    }

    [Test]
    public async Task Compare_LicensesDiffer_StatesBoth()
    {
        var result = Compare(Full(license: "MIT"), Full(license: "Apache-2.0"));

        await Assert.That(result.LicenseChange).IsEqualTo(new LicenseChange("MIT", "Apache-2.0"));
    }

    [Test]
    public async Task Compare_LicensesDifferOnlyInCase_StatesNothing()
    {
        var result = Compare(Full(license: "mit"), Full(license: "MIT"));

        await Assert.That(result.LicenseChange).IsNull();
    }

    [Test]
    public async Task Compare_LicenseAppears_StatesNothing()
    {
        var result = Compare(Full(), Full(license: "MIT"));

        await Assert.That(result.LicenseChange).IsNull();
    }

    [Test]
    public async Task Compare_LicenseDisappears_StatesNothing()
    {
        var result = Compare(Full(license: "MIT"), Full());

        await Assert.That(result.LicenseChange).IsNull();
    }

    [Test]
    public async Task Compare_TypesDropped_NotesIt()
    {
        var result = Compare(Full(hasTypes: true), Full(hasTypes: false));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(
            ["2.0.0 no longer ships the TypeScript type definitions 1.0.0 shipped."]);
    }

    [Test]
    public async Task Compare_TypesAdded_NotesNothing()
    {
        var result = Compare(Full(hasTypes: false), Full(hasTypes: true));

        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task Compare_SizeGrowsByMoreThanAMegabyte_NotesIt()
    {
        var result = Compare(Full(size: 1_200_000), Full(size: 3_400_000));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(["Install size grows from 1.2 MB to 3.4 MB (+183%)."]);
    }

    [Test]
    public async Task Compare_SizeGrowsByMoreThanHalf_NotesIt()
    {
        var result = Compare(Full(size: 20_000), Full(size: 40_000));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(["Install size grows from 20 kB to 40 kB (+100%)."]);
    }

    [Test]
    public async Task Compare_SizeGrowsSlightly_NotesNothing()
    {
        var result = Compare(Full(size: 1_000_000), Full(size: 1_400_000));

        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task Compare_SizeShrinks_NotesNothing()
    {
        var result = Compare(Full(size: 3_400_000), Full(size: 1_200_000));

        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    [Arguments(null, 3_400_000L)]
    [Arguments(1_200_000L, null)]
    public async Task Compare_SizeMissingAtOneEnd_NotesNothing(long? baselineSize, long? targetSize)
    {
        var result = Compare(Full(size: baselineSize), Full(size: targetSize));

        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task Compare_SizeGrowsFromZero_NotesItWithoutAPercentage()
    {
        var result = Compare(Full(size: 0), Full(size: 2_000_000));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(["Install size grows from 0 B to 2 MB."]);
    }

    [Test]
    public async Task Compare_SizeGrowsSlightlyFromZero_NotesNothing()
    {
        var result = Compare(Full(size: 0), Full(size: 500));

        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    [Arguments(3_000_000L, 4_000_000L)]
    [Arguments(20_000L, 30_000L)]
    public async Task Compare_SizeGrowsByExactlyAThreshold_NotesNothing(long baselineSize, long targetSize)
    {
        var result = Compare(Full(size: baselineSize), Full(size: targetSize));

        await Assert.That(result.CompatibilityNotes).IsEmpty();
    }

    [Test]
    public async Task Compare_SizesOfExactlyAKilobyteAndAMegabyte_ReadInThoseUnits()
    {
        var result = Compare(Full(size: 1_000), Full(size: 1_000_000));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(["Install size grows from 1 kB to 1 MB (+99900%)."]);
    }

    [Test]
    public async Task CanCompare_WholeDocument_IsTrue()
    {
        await Assert.That(_comparer.CanCompare(Full())).IsTrue();
    }

    [Test]
    public async Task CanCompare_RestatedDeprecationOnly_IsFalse()
    {
        var restatedOnly = new JsonObject
        {
            ["npm"] = new JsonObject { ["isDeprecated"] = false, ["deprecationMessage"] = null },
        };

        await Assert.That(_comparer.CanCompare(restatedOnly)).IsFalse();
    }

    [Test]
    public async Task CanCompare_StoredBeforeImportPathsWereRead_IsFalse()
    {
        var olderBag = Full();
        olderBag["npm"]!.AsObject().Remove("importPaths");

        await Assert.That(_comparer.CanCompare(olderBag)).IsFalse();
    }

    [Test]
    public async Task CanCompare_NoBag_IsFalse()
    {
        await Assert.That(_comparer.CanCompare(null)).IsFalse();
    }

    private VersionMetadataComparison Compare(JsonObject? baseline, JsonObject? target) =>
        _comparer.Compare(new VersionMetadata("1.0.0", baseline), new VersionMetadata("2.0.0", target));

    private static JsonObject Full(
        string? moduleType = null, string? license = null, bool hasTypes = false, long? size = null, string? deprecated = null,
        string[]? importPaths = null) =>
        new()
        {
            ["npm"] = new JsonObject
            {
                ["isDeprecated"] = deprecated is not null,
                ["deprecationMessage"] = deprecated,
                ["license"] = license,
                ["moduleType"] = moduleType,
                ["hasTypes"] = hasTypes,
                ["unpackedSize"] = size,
                ["importPaths"] = new JsonArray([.. (importPaths ?? []).Select(path => JsonValue.Create(path))]),
                ["hasExportsMap"] = importPaths is not null,
            },
        };
}
