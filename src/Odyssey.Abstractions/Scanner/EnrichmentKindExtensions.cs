namespace Odyssey.Abstractions.Scanner;

/// <summary>Which release notes a later scan may replace, and with what.</summary>
public static class EnrichmentKindExtensions
{
    /// <summary>The lowest kind that is about one version. A store's query compares with it to find the weak notes.</summary>
    public const EnrichmentKind WeakBelow = EnrichmentKind.ChangelogSection;

    extension(EnrichmentKind kind)
    {
        /// <summary>Whether text of this kind may be the same on every version, so a later scan looks for better notes.</summary>
        public bool IsWeak => kind < WeakBelow;

        /// <summary>Whether notes of this kind replace stored ones of <paramref name="storedKind"/>, null when there are none.</summary>
        /// <remarks>A store's query repeats this rule, so that its write is atomic; change them together.</remarks>
        public bool Outranks(EnrichmentKind? storedKind) => storedKind is null || kind > storedKind;

        /// <summary>Whether notes of this kind replace <paramref name="storedNotes"/>: empty ones, or ones of a lower kind.</summary>
        public bool Outranks(string? storedNotes, EnrichmentKind storedKind) =>
            kind.Outranks(string.IsNullOrEmpty(storedNotes) ? null : storedKind);
    }
}
