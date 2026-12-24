using System.Text.Json;

namespace Odyssey.Npm.Scanner;

/// <summary>The paths of an npm package that can be imported, as its <c>exports</c> map lists them.</summary>
internal static class NpmImportPaths
{
    /// <summary>Kept on every stored version, so a package with more, such as one per icon, is not compared.</summary>
    internal const int MaxCount = 200;

    internal const int MaxLength = 200;

    private const string PackageJson = "/package.json";

    private const char BlockedMark = '!';

    /// <summary>
    /// The paths of an <c>exports</c> field; <c>.</c> alone when it only names the package's main file. Empty when there
    /// is no field, or one over the limits: a cut list would make the missing paths look removed. A path the map
    /// blocks with a null starts with <c>!</c>.
    /// </summary>
    public static IReadOnlyList<string> Read(JsonElement? exports)
    {
        if (exports is not { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } field)
            return [];

        if (field.ValueKind != JsonValueKind.Object || !field.EnumerateObject().Any(entry => entry.Name.StartsWith('.')))
            return ["."];

        string[] paths = [.. field.EnumerateObject()
            .Select(entry => entry.Value.ValueKind == JsonValueKind.Null ? BlockedMark + entry.Name : entry.Name)
            .Take(MaxCount + 1)];
        return paths.Length > MaxCount || paths.Any(path => path.Length > MaxLength) ? [] : paths;
    }

    /// <summary>
    /// The baseline's paths the target no longer exports. Empty when the target's are not known. A pattern counts as
    /// removed only when nothing is left under it, since its files may now be listed one by one.
    /// </summary>
    public static IReadOnlyList<string> Removed(IReadOnlyList<string> baseline, IReadOnlyList<string> target)
    {
        if (target.Count == 0)
            return [];

        var blocked = target.Where(IsBlocked).Select(path => ImportPath.Parse(path[1..])).ToList();
        var exported = target.Where(path => !IsBlocked(path)).Select(ImportPath.Parse).ToList();
        return [.. baseline.Where(path => !IsBlocked(path) && !path.EndsWith(PackageJson, StringComparison.Ordinal)
            && !IsExported(ImportPath.Parse(path)))];

        bool IsExported(ImportPath path) => exported.Any(entry => entry.Overlaps(path)
            && !blocked.Any(block => block.Contains(path) && block.IsMoreSpecificThan(entry)));
    }

    private static bool IsBlocked(string path) => path.StartsWith(BlockedMark);

    /// <summary>
    /// A path split around its <c>*</c>; no suffix for a plain path. One ending in a slash is an old pattern.
    /// </summary>
    private readonly record struct ImportPath(string Prefix, string? Suffix)
    {
        public static ImportPath Parse(string path) =>
            path.IndexOf('*') is >= 0 and var star ? new(path[..star], path[(star + 1)..])
            : path.EndsWith('/') ? new(path, string.Empty)
            : new(path, null);

        public bool Contains(ImportPath other)
        {
            if (Suffix is null)
                return this == other;

            return other.Suffix is null
                ? other.Prefix.Length > Prefix.Length + Suffix.Length && StartsLike(other) && EndsWith(other.Prefix, Suffix)
                : StartsLike(other) && EndsWith(other.Suffix, Suffix);
        }

        /// <summary>Whether one import could match both.</summary>
        public bool Overlaps(ImportPath other) =>
            Suffix is null || other.Suffix is null
                ? Contains(other) || other.Contains(this)
                : (StartsLike(other) || other.StartsLike(this)) && (EndsWith(Suffix, other.Suffix) || EndsWith(other.Suffix, Suffix));

        /// <summary>Whether Node picks this entry over the other when an import matches both.</summary>
        public bool IsMoreSpecificThan(ImportPath other) =>
            (Prefix.Length, Suffix?.Length ?? 0).CompareTo((other.Prefix.Length, other.Suffix?.Length ?? 0)) > 0;

        private bool StartsLike(ImportPath other) => other.Prefix.StartsWith(Prefix, StringComparison.Ordinal);

        private static bool EndsWith(string text, string end) => text.EndsWith(end, StringComparison.Ordinal);
    }
}
