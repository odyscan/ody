using System.Text.Json;
using System.Text.RegularExpressions;

namespace Odyssey.Npm.Scanner;

internal sealed partial class NpmKeywordsConverter : NpmLenientConverter<List<string>>
{
    protected override List<string>? Read(JsonElement keywords) => keywords.ValueKind switch
    {
        JsonValueKind.String => NonEmpty(KeywordSeparator().Split(keywords.GetString()!)),
        JsonValueKind.Array => NonEmpty(keywords.EnumerateArray()
            .Where(entry => entry.ValueKind == JsonValueKind.String)
            .Select(entry => entry.GetString()!)),
        _ => null,
    };

    private static List<string> NonEmpty(IEnumerable<string> keywords) =>
        keywords.Where(keyword => keyword.Length > 0).ToList();

    [GeneratedRegex(@",\s+")]
    private static partial Regex KeywordSeparator();
}
