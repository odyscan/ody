using System.Globalization;
using System.Text.Json;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// The migration guides of <c>known-migration-guides.json</c>, for packages that keep them on their docs site.
/// <c>CONTRIBUTING.md</c> says how to add one.
/// </summary>
public static class KnownMigrationGuides
{
    private const string ListResource = "known-migration-guides.json";

    private static readonly JsonSerializerOptions ListOptions =
        new(JsonSerializerOptions.Strict) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Each guide, by lower-case repository and the major it leads to.</summary>
    internal static IReadOnlyDictionary<(string Repository, int Major), KnownGuide> All { get; } = Parse(ReadList());

    /// <summary>The known guides to <paramref name="majors"/> for the package, built in the repository.</summary>
    public static IReadOnlyList<MigrationGuide> Of(GitHubRepo repository, string package, IEnumerable<int> majors)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var name = repository.FullName.ToLowerInvariant();
        return
        [
            .. majors.SelectMany<int, MigrationGuide>(major =>
                All.TryGetValue((name, major), out var guide) && guide.IsFor(package) ? [new(major, guide.Url)] : []),
        ];
    }

    internal static IReadOnlyDictionary<(string Repository, int Major), KnownGuide> Parse(string json)
    {
        var guides =
            from entry in JsonSerializer.Deserialize<Entry[]>(json, ListOptions)!
            let complete = Complete(entry)
            from repository in complete.Repositories
            from guide in complete.Guides
            from major in MajorsOf(repository, guide.Key)
            select (Key: (repository.ToLowerInvariant(), major), Guide: new KnownGuide(Filled(guide.Value, major), complete.Packages));
        return guides.ToDictionary(guide => guide.Key, guide => guide.Guide);
    }

    private static string ReadList()
    {
        using var stream = typeof(KnownMigrationGuides).Assembly.GetManifestResourceStream(ListResource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static Entry Complete(Entry entry) =>
        entry.Repositories.Count > 0
        && entry.Guides.Count > 0
        && entry.Packages is not { Count: 0 }
        && entry.Guides.Values.All(url => !string.IsNullOrWhiteSpace(url))
            ? entry
            : throw new FormatException(
                $"An entry in {ListResource} has an empty part: {JsonSerializer.Serialize(entry, ListOptions)}");

    /// <summary>The majors of <c>"9"</c> or <c>"5-22"</c>.</summary>
    private static IEnumerable<int> MajorsOf(string repository, string range)
    {
        int?[] ends = [.. range.Split('-').Select(MajorOf)];
        return ends switch
        {
            [{ } only] => [only],
            [{ } first, { } last] when first < last => Enumerable.Range(first, last - first + 1),
            _ => throw new FormatException(
                $"{ListResource}: {repository} \"{range}\" is not a major such as \"9\" or a rising range such as \"5-22\"."),
        };
    }

    private static int? MajorOf(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var major) ? major : null;

    private static string Filled(string url, int major) => url
        .Replace("{major}", major.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
        .Replace("{previous}", (major - 1).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>A guide's address, and the packages it is for: null means every package of the repository.</summary>
    internal sealed record KnownGuide(string Url, IReadOnlyList<string>? Packages)
    {
        public bool IsFor(string package) => Packages?.Contains(package, StringComparer.OrdinalIgnoreCase) ?? true;
    }

    private sealed record Entry(
        IReadOnlyList<string> Repositories, IReadOnlyDictionary<string, string> Guides, IReadOnlyList<string>? Packages = null);
}
