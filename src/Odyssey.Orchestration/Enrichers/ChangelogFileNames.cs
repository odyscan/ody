namespace Odyssey.Orchestration.Enrichers;

/// <summary>The file names a changelog is looked for under, shared by the prober and <see cref="GitHubChangelogEnricher"/>.</summary>
internal static class ChangelogFileNames
{
    private static readonly string[] Names =
    [
        "CHANGELOG.md",
        "CHANGELOG",
        "Changelog.txt",
        "CHANGES.md",
        "CHANGES",
        "HISTORY.md",
        "HISTORY",
        "NEWS.md",
        "ReleaseNotes.md",
        "RELEASES.md",
    ];

    /// <summary>
    /// Each name's spellings, in the order they are tried. GitHub paths are case-sensitive, so
    /// <c>changelog.md</c> is a different file from <c>CHANGELOG.md</c>. The extension keeps its case.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> Spellings { get; } = [.. Names.Select(SpellingsOf)];

    public static IReadOnlyList<string> All { get; } = [.. Spellings.SelectMany(spellings => spellings)];

    private static string[] SpellingsOf(string name)
    {
        var dot = name.IndexOf('.');
        var stem = dot < 0 ? name : name[..dot];
        var extension = dot < 0 ? string.Empty : name[dot..];

        var upper = stem.ToUpperInvariant();
        var asListed = stem;
        var titled = stem[..1].ToUpperInvariant() + stem[1..].ToLowerInvariant();
        var lower = stem.ToLowerInvariant();

        return
        [
            .. new[] { upper, asListed, titled, lower }
                .Distinct(StringComparer.Ordinal)
                .Select(spelling => spelling + extension),
        ];
    }
}
