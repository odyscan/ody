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

    private const int MaxListed = 20;

    private const int MaxItemLength = 300;

    /// <summary>
    /// The note for a target its registry has deprecated, worded the same for every ecosystem. It names the
    /// <paramref name="replacement"/> the registry suggests, unless the message already does.
    /// </summary>
    public static string DeprecationNote(string version, string? message, string replacement = "")
    {
        var hasMessage = !string.IsNullOrWhiteSpace(message);
        var isNamed = replacement.Length == 0
            || (hasMessage && message!.Contains(replacement, StringComparison.OrdinalIgnoreCase));
        var note = isNamed
            ? $"{version} is deprecated by its registry"
            : $"{version} is deprecated by its registry, which suggests {replacement} instead";
        return hasMessage ? $"{note}: {message}" : $"{note}.";
    }

    /// <summary>
    /// The items in one line. A publisher picks how many there are and their text, so only the first 20 are named and a
    /// long one is cut.
    /// </summary>
    public static string Listed(IReadOnlyCollection<string> items)
    {
        var named = string.Join(", ", items.Take(MaxListed)
            .Select(item => item.Length > MaxItemLength ? $"{item.Truncated(MaxItemLength)}…" : item));
        return items.Count > MaxListed ? $"{named} and {items.Count - MaxListed} more" : named;
    }
}
