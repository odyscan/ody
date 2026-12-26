namespace Odyssey.Npm.PublicApi;

internal static class PackagePath
{
    public static bool IsRelative(string source) => source is "." or ".." || source.StartsWith("./", StringComparison.Ordinal) || source.StartsWith("../", StringComparison.Ordinal);

    /// <summary>The path <paramref name="source"/> means in the folder of <paramref name="file"/>, or null when it leaves the package.</summary>
    public static string? Combine(string file, string source)
    {
        List<string> parts = [.. file.Split('/')[..^1]];
        foreach (var part in source.Split('/'))
        {
            if (part is "" or ".")
                continue;

            if (part != "..")
                parts.Add(part);
            else if (parts.Count == 0)
                return null;
            else
                parts.RemoveAt(parts.Count - 1);
        }

        return string.Join('/', parts);
    }
}
