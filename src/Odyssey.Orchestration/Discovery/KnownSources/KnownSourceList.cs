using System.Text.Json;

namespace Odyssey.Orchestration.Discovery.KnownSources;

/// <summary>
/// The entries of <c>known-sources.json</c>, for packages whose own metadata does not lead to their release notes.
/// <c>CONTRIBUTING.md</c> says how to add one.
/// </summary>
public static class KnownSourceList
{
    private const string ListResource = "known-sources.json";

    /// <summary>Each entry, by ecosystem and package id.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, KnownSource>> All { get; } = Parse(ReadList());

    private static readonly HashSet<string> PageUrls =
        [.. All.Values.SelectMany(packages => packages.Values).Select(source => source.Page?.Url).OfType<string>()];

    /// <summary>The package's entry, or null when the list leaves it out.</summary>
    public static KnownSource? Of(string ecosystem, string package) =>
        All.GetValueOrDefault(ecosystem)?.GetValueOrDefault(package);

    /// <summary>Whether <paramref name="url"/> is a page of the list. No other web page is read as a changelog.</summary>
    internal static bool HasPage(string url) => PageUrls.Contains(url);

    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, KnownSource>> Parse(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string?>>>(json, JsonSerializerOptions.Strict)!
            .ToDictionary(ecosystem => ecosystem.Key, ecosystem => ByPackage(ecosystem.Value), StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<string, KnownSource> ByPackage(Dictionary<string, string?> entries)
    {
        var sources = new Dictionary<string, KnownSource>(StringComparer.OrdinalIgnoreCase);
        foreach (var (package, source) in entries)
        {
            if (!sources.TryAdd(package, SourceOf(package, source)))
                throw new FormatException($"{ListResource}: {package} is listed twice; upper and lower case are the same package.");
        }

        return sources;
    }

    private static KnownSource SourceOf(string package, string? source) =>
        KnownSource.Parse(source ?? string.Empty)
        ?? throw new FormatException(
            $"{ListResource}: {package} names \"{source}\", not a repository such as \"owner/repo\" or an https web page.");

    private static string ReadList()
    {
        using var stream = typeof(KnownSourceList).Assembly.GetManifestResourceStream(ListResource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
