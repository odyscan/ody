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

    private static readonly Dictionary<string, KnownSource> ByPageUrl = PagesOf(All).ToDictionary(source => source.Page!.Url);

    /// <summary>The package's entry, or null when the list leaves it out.</summary>
    public static KnownSource? Of(string ecosystem, string package) =>
        All.GetValueOrDefault(ecosystem)?.GetValueOrDefault(package);

    /// <summary>Whether <paramref name="url"/> is a page of the list. No other web page is read as a changelog.</summary>
    internal static bool HasPage(string url) => ByPageUrl.ContainsKey(url);

    /// <summary>The <see cref="KnownSource.OtherProducts"/> to read on the page at <paramref name="url"/>.</summary>
    internal static IReadOnlyList<string> OtherProductsOn(string url) => ByPageUrl[url].OtherProducts;

    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, KnownSource>> Parse(string json)
    {
        var all = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, JsonElement>>>(json, JsonSerializerOptions.Strict)!
            .ToDictionary(ecosystem => ecosystem.Key, ecosystem => ByPackage(ecosystem.Value), StringComparer.OrdinalIgnoreCase);
        var shared = PagesOf(all).CountBy(source => source.Page!.Url).FirstOrDefault(page => page.Value > 1).Key;
        return shared is null
            ? all
            : throw new FormatException($"{ListResource}: two packages list {shared}, and one page has one list of products.");
    }

    private static IEnumerable<KnownSource> PagesOf(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, KnownSource>> all) =>
        all.Values.SelectMany(packages => packages.Values).Where(source => source.Page is not null);

    private static IReadOnlyDictionary<string, KnownSource> ByPackage(Dictionary<string, JsonElement> entries)
    {
        var sources = new Dictionary<string, KnownSource>(StringComparer.OrdinalIgnoreCase);
        foreach (var (package, source) in entries)
        {
            if (!sources.TryAdd(package, SourceOf(package, source)))
                throw new FormatException($"{ListResource}: {package} is listed twice; upper and lower case are the same package.");
        }

        return sources;
    }

    private static KnownSource SourceOf(string package, JsonElement entry)
    {
        try
        {
            return Read(entry) ?? throw new FormatException(
                $"{ListResource}: {package} has {entry}, not a repository such as \"owner/repo\", an https web page, "
                + "or a \"page\" with different \"otherProducts\" of one or two words.");
        }
        catch (JsonException ex)
        {
            throw new FormatException($"{ListResource}: {package} has {entry}. {ex.Message}", ex);
        }
    }

    private static KnownSource? Read(JsonElement entry) =>
        entry.ValueKind == JsonValueKind.String
            ? KnownSource.Parse(entry.GetString()!)
            : entry.Deserialize<ListedPage>(JsonSerializerOptions.Strict) is { } page ? KnownSource.Parse(page) : null;

    private static string ReadList()
    {
        using var stream = typeof(KnownSourceList).Assembly.GetManifestResourceStream(ListResource)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
