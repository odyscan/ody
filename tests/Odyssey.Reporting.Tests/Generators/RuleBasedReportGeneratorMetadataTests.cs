using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Reporting;
using Odyssey.Reporting.Generators;
using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Tests.Generators;

public sealed class RuleBasedReportGeneratorMetadataTests
{
    [Test]
    public async Task GenerateAsync_ComparerFindsBreakingChange_ListsItAndGradesCritical()
    {
        var generator = GeneratorWith(new FakeComparer("npm", new(["Switches to ES modules."], null, [])));

        var result = await generator.GenerateAsync(Request("npm", "1.0.0", "1.1.0"), CancellationToken.None);

        await Assert.That(result.Metadata.BreakingChanges).IsEquivalentTo(["Switches to ES modules."]);
        await Assert.That(result.Severity).IsEqualTo(Severity.Critical);
        await Assert.That(result.Summary).Contains("1 breaking change(s)");
    }

    [Test]
    public async Task GenerateAsync_ComparerFindsLicenseChange_StatesItWithoutRaisingSeverity()
    {
        var generator = GeneratorWith(new FakeComparer("npm", new([], new LicenseChange("MIT", "Apache-2.0"), [])));

        var result = await generator.GenerateAsync(Request("npm", "1.0.0", "1.0.1"), CancellationToken.None);

        await Assert.That(result.Metadata.LicenseChange).IsEqualTo(new LicenseChange("MIT", "Apache-2.0"));
        await Assert.That(result.Severity).IsEqualTo(Severity.Low);
    }

    [Test]
    public async Task GenerateAsync_ComparerFindsNotes_CarriesThemAsCompatibilityNotes()
    {
        var generator = GeneratorWith(new FakeComparer("nuget", new([], null, ["1.1.0 is deprecated by its registry."])));

        var result = await generator.GenerateAsync(Request("nuget", "1.0.0", "1.1.0"), CancellationToken.None);

        await Assert.That(result.Metadata.CompatibilityNotes).IsEquivalentTo(["1.1.0 is deprecated by its registry."]);
        await Assert.That(result.Severity).IsEqualTo(Severity.Medium);
    }

    [Test]
    public async Task GenerateAsync_WithComparer_HandsItTheBaselineAndTheLastVersionsMetadata()
    {
        var comparer = new FakeComparer("npm", VersionMetadataComparison.None);
        var baseline = new JsonObject { ["npm"] = new JsonObject { ["license"] = "MIT" } };
        var target = new JsonObject { ["npm"] = new JsonObject { ["license"] = "ISC" } };
        var request = new ReportRequest("pkg", "npm", "1.0.0", "1.2.0", [
            new VersionChangelog("1.1.0", DateTime.UtcNow, [], new JsonObject()),
            new VersionChangelog("1.2.0", DateTime.UtcNow, [], target),
        ])
        {
            BaselineMetadata = baseline,
        };

        await GeneratorWith(comparer).GenerateAsync(request, CancellationToken.None);

        await Assert.That(comparer.Baseline).IsEqualTo(new VersionMetadata("1.0.0", baseline));
        await Assert.That(comparer.Target).IsEqualTo(new VersionMetadata("1.2.0", target));
    }

    [Test]
    public async Task GenerateAsync_ListsEachVersionWithItsReleaseDateAndNotesLink()
    {
        var released = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        var request = new ReportRequest("pkg", "npm", "1.0.0", "1.2.0", [
            new VersionChangelog("1.1.0", DateTime.MinValue, [], null),
            new VersionChangelog("1.2.0", released, ["- Fixed"], null) { NotesUrl = "https://example.test/1.2.0" },
        ]);

        var result = await GeneratorWith(new FakeComparer("nuget", VersionMetadataComparison.None))
            .GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.Versions).IsEquivalentTo([
            new ReportedVersion("1.1.0", null, null),
            new ReportedVersion("1.2.0", released, "https://example.test/1.2.0"),
        ]);
    }

    [Test]
    public async Task GenerateAsync_ReleaseDateWithNoKind_IsListedAsUtc()
    {
        var request = new ReportRequest("pkg", "npm", "1.0.0", "1.1.0", [
            new VersionChangelog("1.1.0", new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Unspecified), [], null),
        ]);

        var result = await GeneratorWith(new FakeComparer("nuget", VersionMetadataComparison.None))
            .GenerateAsync(request, CancellationToken.None);

        await Assert.That(result.Metadata.Versions[0].ReleasedAt!.Value.Kind).IsEqualTo(DateTimeKind.Utc)
            .Because("registry dates are UTC, and a reader would take a date with no kind as local time");
    }

    [Test]
    public async Task GenerateAsync_NoComparerForTheEcosystem_AddsNothing()
    {
        var comparer = new FakeComparer("nuget", new(["never"], new LicenseChange("A", "B"), ["never"]));

        var result = await GeneratorWith(comparer).GenerateAsync(Request("npm", "1.0.0", "1.1.0"), CancellationToken.None);

        await Assert.That(comparer.Baseline).IsNull();
        await Assert.That(result.Metadata.BreakingChanges).IsEmpty();
        await Assert.That(result.Metadata.LicenseChange).IsNull();
        await Assert.That(result.Metadata.CompatibilityNotes).IsEmpty();
    }

    private static RuleBasedReportGenerator GeneratorWith(IVersionMetadataComparer comparer) =>
        new(NullLogger<RuleBasedReportGenerator>.Instance, [comparer]);

    private static ReportRequest Request(string ecosystem, string from, string to) =>
        new("pkg", ecosystem, from, to, [new VersionChangelog(to, DateTime.UtcNow, [], null)]);

    private sealed class FakeComparer(string ecosystem, VersionMetadataComparison result) : IVersionMetadataComparer
    {
        public string Ecosystem => ecosystem;

        public VersionMetadata? Baseline { get; private set; }

        public VersionMetadata? Target { get; private set; }

        public bool CanCompare(JsonObject? bag) => bag is not null;

        public VersionMetadataComparison Compare(VersionMetadata baseline, VersionMetadata target)
        {
            Baseline = baseline;
            Target = target;
            return result;
        }

        public string? DeprecationNote(VersionMetadata version) => null;
    }
}
