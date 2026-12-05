using System.Text.Json.Nodes;

namespace Odyssey.Abstractions.Reporting;

/// <summary>
/// Compares one ecosystem's registry metadata between a change report's two ends, the version the reader is on and
/// the one proposed, never the versions between. An unreadable baseline gives no comparison, but a fact about the
/// target alone, such as its deprecation, still holds.
/// </summary>
public interface IVersionMetadataComparer : IEcosystemKeyed
{
    /// <summary>
    /// Whether <paramref name="bag"/> holds enough of its version's registry document to compare. A scan
    /// fetches a version in use whose stored bag fails this.
    /// </summary>
    bool CanCompare(JsonObject? bag);

    /// <summary>
    /// What changed between <paramref name="baseline"/> and <paramref name="target"/> that a reader needs
    /// to know.
    /// </summary>
    VersionMetadataComparison Compare(VersionMetadata baseline, VersionMetadata target);

    /// <summary>
    /// The <see cref="VersionMetadataComparison.DeprecationNote"/> for <paramref name="version"/>, or null
    /// when its registry has not deprecated it.
    /// </summary>
    string? DeprecationNote(VersionMetadata version);
}
