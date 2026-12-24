using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;
using Odyssey.NuGet.Scanner;

namespace Odyssey.NuGet.Tests.Scanner;

public sealed partial class NuGetVersionMetadataComparerTests
{
    private readonly NuGetVersionMetadataComparer _comparer = new();

    [Test]
    public async Task Compare_LicenseExpressionsDiffer_StatesBoth()
    {
        var result = Compare(Bag(license: "MIT"), Bag(license: "Apache-2.0"));

        await Assert.That(result.LicenseChange).IsEqualTo(new LicenseChange("MIT", "Apache-2.0"));
        await Assert.That(result.BreakingChanges).IsEmpty();
    }

    [Test]
    public async Task Compare_LicenseExpressionAppears_StatesNothing()
    {
        var result = Compare(Bag(), Bag(license: "MIT"));

        await Assert.That(result.LicenseChange).IsNull();
    }

    [Test]
    public async Task Compare_LicenseExpressionDisappears_StatesNothing()
    {
        var result = Compare(Bag(license: "MIT"), Bag());

        await Assert.That(result.LicenseChange).IsNull();
    }

    [Test]
    public async Task Compare_LicenseExpressionsDifferOnlyInCase_StatesNothing()
    {
        var result = Compare(Bag(license: "mit"), Bag(license: "MIT"));

        await Assert.That(result.LicenseChange).IsNull();
    }

    [Test]
    public async Task Compare_DeprecatedTarget_NotesItWithTheMessage()
    {
        var result = Compare(Bag(), Bag(deprecated: "Legacy package"));

        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(["2.0.0 is deprecated by its registry: Legacy package"]);
    }

    [Test]
    public async Task DeprecationNote_Deprecated_StatesItWithTheMessage()
    {
        await Assert.That(_comparer.DeprecationNote(new VersionMetadata("1.0.0", Bag(deprecated: "Legacy package"))))
            .IsEqualTo("1.0.0 is deprecated by its registry: Legacy package");
    }

    [Test]
    [Arguments("Legacy package", "1.0.0 is deprecated by its registry, which suggests Other.Package instead: Legacy package")]
    [Arguments("", "1.0.0 is deprecated by its registry, which suggests Other.Package instead.")]
    [Arguments("Use other.package.", "1.0.0 is deprecated by its registry: Use other.package.")]
    public async Task DeprecationNote_WithAnAlternatePackage_NamesItOnce(string message, string expected)
    {
        var bag = Bag(deprecated: message, alternatePackage: "Other.Package");

        await Assert.That(_comparer.DeprecationNote(new VersionMetadata("1.0.0", bag))).IsEqualTo(expected);
    }

    [Test]
    public async Task DeprecationNote_NotDeprecated_IsNull()
    {
        await Assert.That(_comparer.DeprecationNote(new VersionMetadata("1.0.0", Bag()))).IsNull();
        await Assert.That(_comparer.DeprecationNote(new VersionMetadata("1.0.0", null))).IsNull();
    }

    [Test]
    public async Task Compare_NoBaselineMetadata_StillNotesADeprecatedTarget()
    {
        var result = Compare(null, Bag(license: "MIT", deprecated: ""));

        await Assert.That(result.LicenseChange).IsNull();
        await Assert.That(result.CompatibilityNotes).IsEquivalentTo(["2.0.0 is deprecated by its registry."]);
    }

    [Test]
    public async Task CanCompare_AnyBag_IsTrue()
    {
        await Assert.That(_comparer.CanCompare(Bag())).IsTrue();
    }

    [Test]
    public async Task CanCompare_NoBag_IsFalse()
    {
        await Assert.That(_comparer.CanCompare(null)).IsFalse();
    }

    private VersionMetadataComparison Compare(JsonObject? baseline, JsonObject? target) =>
        _comparer.Compare(new VersionMetadata("1.0.0", baseline), new VersionMetadata("2.0.0", target));

    private static JsonObject Bag(string? license = null, string? deprecated = null, string alternatePackage = "") =>
        new()
        {
            ["nuget"] = new JsonObject
            {
                ["isDeprecated"] = deprecated is not null,
                ["deprecationMessage"] = deprecated,
                ["alternatePackageId"] = alternatePackage,
                ["licenseExpression"] = license,
            },
        };
}
