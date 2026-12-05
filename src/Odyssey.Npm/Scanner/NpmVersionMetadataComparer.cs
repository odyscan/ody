using System.Globalization;
using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;

namespace Odyssey.Npm.Scanner;

/// <summary>
/// Compares npm registry metadata between a change report's two ends: a CommonJS → ES modules switch
/// (breaking), a license change, and the target's deprecation, dropped type definitions and notable
/// install-size growth (compatibility notes).
/// </summary>
public sealed class NpmVersionMetadataComparer : IVersionMetadataComparer
{
    private const long NotableGrowthBytes = 1_000_000;
    private const double NotableGrowthRatio = 0.5;

    public string Ecosystem => NpmEcosystem.Key;

    public bool CanCompare(JsonObject? bag) => NpmVersionMetadataBag.IsComplete(bag);

    public VersionMetadataComparison Compare(VersionMetadata baseline, VersionMetadata target)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(target);

        List<string> breaking = [];
        List<string> notes = [];
        LicenseChange? licenseChange = null;

        if (DeprecationNote(target) is { } deprecationNote)
            notes.Add(deprecationNote);

        if (CanCompare(baseline.Bag) && CanCompare(target.Bag))
        {
            if (!NpmVersionMetadataBag.IsEsModule(baseline.Bag) && NpmVersionMetadataBag.IsEsModule(target.Bag))
                breaking.Add("Switches from CommonJS to ES modules (\"type\": \"module\"); require() of this package fails.");

            licenseChange = LicenseChange.Between(
                NpmVersionMetadataBag.License(baseline.Bag), NpmVersionMetadataBag.License(target.Bag));

            if (NpmVersionMetadataBag.HasTypes(baseline.Bag) && !NpmVersionMetadataBag.HasTypes(target.Bag))
                notes.Add($"{target.Version} no longer ships the TypeScript type definitions {baseline.Version} shipped.");

            if (SizeGrowthNote(NpmVersionMetadataBag.UnpackedSize(baseline.Bag), NpmVersionMetadataBag.UnpackedSize(target.Bag)) is { } sizeNote)
                notes.Add(sizeNote);
        }

        return new VersionMetadataComparison(breaking, licenseChange, notes);
    }

    public string? DeprecationNote(VersionMetadata version) =>
        NpmVersionMetadataBag.IsDeprecated(version.Bag)
            ? VersionMetadataComparison.DeprecationNote(version.Version, NpmVersionMetadataBag.DeprecationMessage(version.Bag))
            : null;

    private static string? SizeGrowthNote(long? from, long? to)
    {
        if (from is not { } fromBytes || to is not { } toBytes)
            return null;

        var growth = toBytes - fromBytes;
        var ratio = fromBytes > 0 ? (double)growth / fromBytes : 0;
        if (growth <= NotableGrowthBytes && ratio <= NotableGrowthRatio)
            return null;

        var percent = fromBytes > 0 ? string.Create(CultureInfo.InvariantCulture, $" (+{ratio * 100:0}%)") : string.Empty;
        return $"Install size grows from {FormatSize(fromBytes)} to {FormatSize(toBytes)}{percent}.";
    }

    private static string FormatSize(long bytes) =>
        bytes >= 1_000_000 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_000_000d:0.#} MB")
        : bytes >= 1_000 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1_000d:0.#} kB")
        : $"{bytes} B";
}
