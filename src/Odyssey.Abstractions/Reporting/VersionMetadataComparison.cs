namespace Odyssey.Abstractions.Reporting;

/// <summary>What an <see cref="IVersionMetadataComparer"/> found between a report's two ends.</summary>
/// <param name="BreakingChanges">Lines for the report's breaking-change list; any one makes it Critical.</param>
/// <param name="LicenseChange">The two ends' licenses when they differ, otherwise null.</param>
/// <param name="CompatibilityNotes">Caveats about the target, which carry no severity.</param>
public sealed record VersionMetadataComparison(
    IReadOnlyList<string> BreakingChanges,
    LicenseChange? LicenseChange,
    IReadOnlyList<string> CompatibilityNotes)
{
    public static VersionMetadataComparison None { get; } = new([], null, []);

    /// <summary>The note for a target its registry has deprecated, worded the same for every ecosystem.</summary>
    public static string DeprecationNote(string version, string? message) =>
        string.IsNullOrWhiteSpace(message)
            ? $"{version} is deprecated by its registry."
            : $"{version} is deprecated by its registry: {message}";
}
