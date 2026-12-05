namespace Odyssey.Abstractions.Scanner;

/// <summary>The word a <see cref="ScanSourceType"/> is stored, sent and logged as.</summary>
public static class ScanSourceTypeExtensions
{
    private static readonly Dictionary<ScanSourceType, string> Words = new()
    {
        [ScanSourceType.NuGet] = "nuget", // ecosystem-literal: a source type's word; Abstractions sits below the engines
        [ScanSourceType.Npm] = "npm", // ecosystem-literal: a source type's word; Abstractions sits below the engines
        [ScanSourceType.GitHubReleases] = "github-releases",
        [ScanSourceType.Changelog] = "changelog",
        [ScanSourceType.Rss] = "rss",
        [ScanSourceType.OpenApiSpec] = "openapi-spec",
        [ScanSourceType.Blog] = "blog",
        [ScanSourceType.Custom] = "custom",
    };

    private static readonly Dictionary<string, ScanSourceType> TypesByWord =
        Words.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    extension(ScanSourceType type)
    {
        public string Word => Words.TryGetValue(type, out var word)
            ? word
            : throw new ArgumentOutOfRangeException(nameof(type), type, null);
    }

    extension(ScanSourceType)
    {
        /// <summary>
        /// The type <paramref name="word"/> names, or null for an empty word or one outside the closed set. Case
        /// counts: every writer uses the lowercase word.
        /// </summary>
        public static ScanSourceType? FromWord(string? word) =>
            word is not null && TypesByWord.TryGetValue(word, out var type) ? type : null;
    }
}
