namespace Odyssey.Abstractions.Scanner;

/// <summary>
/// Whether an <see cref="IVersionEnricher"/> passed over something that may answer later, such as a page that timed out.
/// Its answer is still used, but not saved for the next scan. Follows the async call, since the failed read can be deep.
/// </summary>
public sealed class ReadGaps
{
    private static readonly AsyncLocal<ReadGaps?> Current = new();

    private volatile bool _any;

    private volatile string _unreadNotesPage = string.Empty;

    private ReadGaps()
    {
    }

    public bool Any => _any;

    /// <summary>The page the version's notes are said to be on, when they could not be read from it; empty when none.</summary>
    public string UnreadNotesPage => _unreadNotesPage;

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

    /// <summary>
    /// Names the page the notes could not be read from; the first one named stays. Not a gap: the page may never be
    /// readable.
    /// </summary>
    public static void ReportUnreadNotesPage(string url)
    {
        if (Current.Value is { UnreadNotesPage.Length: 0 } gaps)
            gaps._unreadNotesPage = url;
    }
}
