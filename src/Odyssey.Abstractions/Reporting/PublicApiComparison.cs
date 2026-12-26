namespace Odyssey.Abstractions.Reporting;

/// <summary>What an <see cref="IPublicApiComparer"/> found between the published files of a package's two versions.</summary>
/// <param name="Removed">The types and import paths that lost public names.</param>
/// <param name="Obsoleted">One line per type and message for what the newer version marks obsolete.</param>
public sealed record PublicApiComparison(IReadOnlyList<RemovedApi> Removed, IReadOnlyList<string> Obsoleted)
{
    /// <summary>For an upgrade nothing is compared for, or one with nothing to report.</summary>
    public static PublicApiComparison None { get; } = new([], []);

    /// <summary>Why the two versions could not be compared, for the report to say; empty when they were.</summary>
    public string NotCompared { get; init; } = string.Empty;

    /// <summary>Whether a later scan may still get an answer, as after a failed download.</summary>
    public bool MayRetry { get; init; }

    /// <summary>The final answer for packages that can't be compared, such as one that is too big.</summary>
    public static PublicApiComparison Impossible(string reason) => None with { NotCompared = reason };

    /// <summary>The limit on what is kept and shown. Only a package made to fill the disk has more names to lose.</summary>
    public const int MaxLength = 5_000_000;

    public static PublicApiComparison TooLong { get; } = Impossible("the list of removed names is too long");

    public PublicApiComparison WithinLimit()
    {
        var length = Removed.Sum(type => (long)type.Type.Length + type.File.Length + type.Members.Sum(member => (long)member.Length))
            + Obsoleted.Sum(line => (long)line.Length);
        return length > MaxLength ? TooLong : this;
    }

    public static PublicApiComparison Failed(string reason) => None with { NotCompared = reason, MayRetry = true };
}
