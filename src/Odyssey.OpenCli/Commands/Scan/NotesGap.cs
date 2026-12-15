namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// New versions left without notes for one reason, summed over the scan, with the packages that have the most.
/// One line per reason keeps the summary short however many packages a repository has.
/// </summary>
internal sealed record NotesGap(
    string Reason, int Versions, IReadOnlyList<(string Identifier, int Versions)> Largest, int OtherPackages)
{
    public const int ListedPackages = 3;

    public static IReadOnlyList<NotesGap> From(IEnumerable<ScanIntegrationResult> results) =>
    [
        .. results
            .SelectMany(r => r.VersionsWithoutNotes.Select(gap => (gap.Key, r.Entry.Identifier, Versions: gap.Value)))
            .GroupBy(gap => gap.Key, StringComparer.Ordinal)
            .Select(Summarize)
            .OrderByDescending(gap => gap.Versions)
            .ThenBy(gap => gap.Reason, StringComparer.Ordinal),
    ];

    private static NotesGap Summarize(IGrouping<string, (string Reason, string Identifier, int Versions)> reason)
    {
        var packages = reason
            .OrderByDescending(p => p.Versions)
            .ThenBy(p => p.Identifier, StringComparer.Ordinal)
            .Select(p => (p.Identifier, p.Versions))
            .ToList();
        return new NotesGap(
            reason.Key,
            packages.Sum(p => p.Versions),
            [.. packages.Take(ListedPackages)],
            Math.Max(0, packages.Count - ListedPackages));
    }
}
