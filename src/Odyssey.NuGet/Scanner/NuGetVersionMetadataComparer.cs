using System.Text.Json.Nodes;
using Odyssey.Abstractions.Reporting;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// Compares NuGet registry metadata between a change report's two ends: a license change, and the
/// target's deprecation as a compatibility note.
/// </summary>
public sealed class NuGetVersionMetadataComparer : IVersionMetadataComparer
{
    /// <inheritdoc />
    public string Ecosystem => NuGetEcosystem.Key;

    /// <inheritdoc />
    /// <remarks>Every bag the NuGet detector writes is whole.</remarks>
    public bool CanCompare(JsonObject? bag) => bag is not null;

    /// <inheritdoc />
    public VersionMetadataComparison Compare(VersionMetadata baseline, VersionMetadata target)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(target);

        var licenseChange = LicenseChange.Between(
            NuGetVersionMetadataBag.LicenseExpression(baseline.Bag), NuGetVersionMetadataBag.LicenseExpression(target.Bag));

        IReadOnlyList<string> notes = DeprecationNote(target) is { } note ? [note] : [];

        return new VersionMetadataComparison([], licenseChange, notes);
    }

    /// <inheritdoc />
    public string? DeprecationNote(VersionMetadata version) =>
        NuGetVersionMetadataBag.IsDeprecated(version.Bag)
            ? VersionMetadataComparison.DeprecationNote(version.Version, NuGetVersionMetadataBag.DeprecationMessage(version.Bag))
            : null;
}
