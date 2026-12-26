using System.Text.Json;
using Odyssey.Npm.Scanner;

namespace Odyssey.Npm.PublicApi;

/// <summary>The import paths of a package that have type definitions.</summary>
internal static class PackageFilesExtensions
{
    internal const string Main = ".";

    private const string Require = "require";

    private const int MaxDepth = 50;

    /// <summary>
    /// The keys of an <c>exports</c> entry that are followed, as TypeScript follows them for an <c>import</c>. One such as
    /// <c>types@&lt;5.0</c> is for older versions of it.
    /// </summary>
    private static readonly string[] Conditions = ["types", "import", "module", "node", "default", "development", "production"];

    extension(PackageFiles files)
    {
        /// <summary>
        /// The type definition file of each import path, as <c>.</c> or <c>./link</c>. The <c>exports</c> map lists them.
        /// Without one they are the main file and those in the top folder: any file can be imported then, but the deeper
        /// ones are not meant for users. A path with a <c>*</c> is left out.
        /// </summary>
        public IReadOnlyDictionary<string, string> EntryPoints()
        {
            var found = new Dictionary<string, string>(StringComparer.Ordinal);
            var exports = files.Exports;
            if (exports.ValueKind == JsonValueKind.Object && exports.EnumerateObject().Any(entry => entry.Name.StartsWith('.')))
            {
                foreach (var entry in exports.EnumerateObject().Where(entry => !entry.Name.Contains('*')))
                {
                    if (files.Target(entry.Value) is { } file)
                        found[entry.Name] = file;
                }

                if (exports.TryGetProperty(Main, out _) && !found.ContainsKey(Main) && files.MainTypes() is { } types)
                    found[Main] = types;
                return found;
            }

            if ((files.Target(exports) ?? files.MainTypes()) is { } main)
                found[Main] = main;
            if (files.HasExports)
                return found;

            foreach (var file in files.TypeFiles.Where(file => !file.Contains('/')))
                found.TryAdd($"./{PackageFiles.WithoutTypeEnding(file)}", file);
            found.Remove("./index");
            return found;
        }

        /// <summary>The import paths this version had and <paramref name="after"/> does not, when the registry's metadata can't tell.</summary>
        public IReadOnlyList<string> RemovedPaths(IEnumerable<string> paths, PackageFiles after, bool isTypesOnly)
        {
            if (files.HasExports)
                return [];

            string[] importable = [.. paths.Where(path => path != Main && (isTypesOnly || files.HasCode(path[2..])))];
            return after.HasExports
                ? NpmImportPaths.Removed(importable, NpmImportPaths.Read(after.Exports))
                : [.. importable.Where(path => !after.HasCode(path[2..]) && after.FindTypes(path[2..]) is null)];
        }

        private string? MainTypes()
        {
            string?[] places = [files.Field("types"), files.Field("typings"), files.Field("main"), string.Empty];
            return places.OfType<string>().Select(place => files.FindTypes(Normalized(place))).FirstOrDefault(file => file is not null);
        }

        private string? Field(string field) =>
            files.PackageJson.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        /// <summary>What an <c>import</c> gets. What only a <c>require</c> gets is used when there is nothing else.</summary>
        private string? Target(JsonElement value) => files.Target(value, Conditions, 0) ?? files.Target(value, [.. Conditions, Require], 0);

        private string? Target(JsonElement value, string[] conditions, int depth) => value.ValueKind switch
        {
            _ when depth > MaxDepth => null,
            JsonValueKind.String => files.FindTypes(Normalized(value.GetString()!)),
            JsonValueKind.Array => value.EnumerateArray().Select(item => files.Target(item, conditions, depth + 1)).FirstOrDefault(file => file is not null),
            JsonValueKind.Object => value.EnumerateObject()
                .Where(entry => conditions.Contains(entry.Name, StringComparer.Ordinal))
                .Select(entry => files.Target(entry.Value, conditions, depth + 1))
                .FirstOrDefault(file => file is not null),
            _ => null,
        };
    }

    private static string Normalized(string path) => PackagePath.Combine(string.Empty, path) ?? path;
}
