namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// Whether an <see cref="IVersionEnricher"/> passed over something that may answer later, such as a page that timed out.
/// Its answer is still used, but not saved for the next scan. Follows the async call, since the failed read can be deep.
/// </summary>
public sealed class ReadGaps
{
    private static readonly AsyncLocal<ReadGaps?> Current = new();

    private volatile bool _any;

    private ReadGaps()
    {
    }

    public bool Any => _any;

    /// <summary>Collects the gaps reported by what the calling async method awaits from here on.</summary>
    public static ReadGaps Track() => Current.Value = new ReadGaps();

    /// <summary>
    /// Reports a gap; does nothing when no one is tracking. Call it outside any cached fetch, so each caller that gets
    /// the cached failure reports it.
    /// </summary>
    public static void Report()
    {
        if (Current.Value is { } gaps)
            gaps._any = true;
    }
}
