using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Odyssey.Npm.PublicApi;

/// <summary>The type definitions in a downloaded npm package, and the names of its other files.</summary>
internal sealed class PackageFiles
{
    /// <summary>The limit on the whole unpacked package, so a small one can't unpack to gigabytes.</summary>
    internal const long MaxUnpackedBytes = 1024L * 1024 * 1024;

    /// <summary>The limit on the files that are kept. All but the largest packages, such as googleapis, need a tenth.</summary>
    internal const long MaxKeptBytes = 100L * 1024 * 1024;

    /// <summary>Far above any real package.</summary>
    internal const int MaxFiles = 200_000;

    /// <summary>Far above any real path.</summary>
    internal const int MaxPathLength = 1024;

    private const string Manifest = "package.json";

    private static readonly string[] TypeEndings = [".d.ts", ".d.mts", ".d.cts"];

    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly HashSet<string> _folders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]?> _types = new(StringComparer.Ordinal);

    /// <summary>What <c>package.json</c> says; an empty object when there is none.</summary>
    public JsonElement PackageJson { get; private set; } = JsonElement.Parse("{}");

    /// <summary>What the package says users can import; undefined when it does not say, so they can import any file.</summary>
    public JsonElement Exports { get; private set; }

    public bool HasExports => Exports.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);

    /// <summary>The paths of the type definition files.</summary>
    public IReadOnlyCollection<string> TypeFiles => _types.Keys;

    /// <exception cref="InvalidDataException">The content is not a gzip file, or unpacks to too much.</exception>
    /// <exception cref="JsonException">The <c>package.json</c> is not JSON.</exception>
    public static PackageFiles Read(byte[] package, CancellationToken cancellationToken)
    {
        var files = new PackageFiles();
        using var unpacked = new LimitedReadStream(new GZipStream(new MemoryStream(package), CompressionMode.Decompress), MaxUnpackedBytes);
        using var tar = new TarReader(unpacked);
        var kept = 0L;
        while (tar.GetNextEntry() is { } entry)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.Name.IndexOf('/') is not (>= 0 and var slash))
                continue;

            var path = entry.Name[(slash + 1)..];
            var isKept = path == Manifest || IsTypeFile(path);
            files.AddName(path);
            kept += path.Length + (isKept ? entry.Length : 0);
            if (kept > MaxKeptBytes)
                throw new InvalidDataException("The package has too many type definitions.");

            if (!isKept)
                continue;

            files.Keep(path, entry.DataStream);
        }

        return files;
    }

    public static bool IsTypeFile(string path) => TypeEndings.Any(ending => path.EndsWith(ending, StringComparison.Ordinal));

    /// <summary>The path without what makes it a type definition file, so <c>link.d.ts</c> gives <c>link</c>.</summary>
    public static string WithoutTypeEnding(string path) =>
        TypeEndings.FirstOrDefault(ending => path.EndsWith(ending, StringComparison.Ordinal)) is { } found ? path[..^found.Length] : path;

    /// <summary>The text of a type definition file, once: this lets go of it.</summary>
    public string TakeText(string path)
    {
        var text = Encoding.UTF8.GetString(_types[path] ?? throw new InvalidOperationException($"{path} was already read."));
        _types[path] = null;
        return text;
    }

    /// <summary>The type definition file a module path means, or null when the package has none for it.</summary>
    public string? FindTypes(string path)
    {
        string[] places =
        [
            path,
            .. path.EndsWith(".js", StringComparison.Ordinal) ? [$"{path[..^3]}.d.ts"] : (string[])[],
            .. path.EndsWith(".mjs", StringComparison.Ordinal) ? [$"{path[..^4]}.d.mts"] : (string[])[],
            .. path.EndsWith(".cjs", StringComparison.Ordinal) ? [$"{path[..^4]}.d.cts"] : (string[])[],
            .. TypeEndings.Select(ending => path + ending),
            .. TypeEndings.Select(ending => path.Length == 0 ? $"index{ending}" : $"{path}/index{ending}"),
        ];
        return places.FirstOrDefault(_types.ContainsKey);
    }

    /// <summary>Whether the package has a file or folder, other than types, that an import of <paramref name="path"/> could load.</summary>
    public bool HasCode(string path) =>
        _folders.Contains(path) || _names.Contains(path)
        || _names.Contains($"{path}.js") || _names.Contains($"{path}.cjs") || _names.Contains($"{path}.mjs") || _names.Contains($"{path}.json");

    private void AddName(string path)
    {
        if (path.Length > MaxPathLength)
            throw new InvalidDataException("The package has a path that is too long.");

        _names.Add(path);
        if (path.IndexOf('/') is > 0 and var end)
            _folders.Add(path[..end]);
        if (_names.Count > MaxFiles)
            throw new InvalidDataException("The package has too many files.");
    }

    private void Keep(string path, Stream? content)
    {
        var bytes = new MemoryStream();
        content?.CopyTo(bytes);
        if (path == Manifest)
        {
            bytes.Position = 0;
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return;

            PackageJson = document.RootElement.Clone();
            Exports = PackageJson.TryGetProperty("exports", out var exports) ? exports : default;
        }
        else
        {
            _types[path] = bytes.ToArray();
        }
    }
}
