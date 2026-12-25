using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using NuGet.Frameworks;

namespace Odyssey.NuGet.PublicApi;

/// <summary>The assemblies a project compiles against, by target framework, in a downloaded package.</summary>
internal sealed class PackageLibraries : IDisposable
{
    /// <summary>The limit on one framework's unpacked assemblies, so a small package can't unpack to gigabytes.</summary>
    internal const long MaxUnpackedBytes = 200L * 1024 * 1024;

    /// <summary>Far above any real package. Every framework is matched against all the others.</summary>
    internal const int MaxFrameworks = 100;

    /// <summary>Far above any real package.</summary>
    internal const int MaxAssemblies = 10_000;

    /// <summary>The folders with assemblies to compile against. A project ignores <c>lib</c> when it can use one in <c>ref</c>.</summary>
    private static readonly string[] Folders = ["ref", "lib"];

    private static readonly FrameworkReducer Reducer = new();

    private readonly ZipArchive _archive;
    private readonly ILookup<string, Assembly> _assemblies;

    /// <exception cref="InvalidDataException">The content is not a zip file.</exception>
    /// <exception cref="BadImageFormatException">It has too many assemblies or target frameworks.</exception>
    public PackageLibraries(byte[] package)
    {
        _archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        (ZipArchiveEntry Entry, string[] Path)[] files =
        [
            .. _archive.Entries
                .Select(entry => (Entry: entry, Path: entry.FullName.Split('/')))
                .Where(file => file.Path.Length is 2 or 3
                    && Folders.Contains(file.Path[0], StringComparer.Ordinal)
                    && file.Path[^1].EndsWith(".dll", StringComparison.OrdinalIgnoreCase)),
        ];
        IsEmpty = files.Length == 0;
        if (files.Length > MaxAssemblies)
            throw new BadImageFormatException("The package has too many assemblies.");

        _assemblies = files
            .Where(file => file.Path.Length == 3)
            .Select(file => (Folder: file.Path[0], Assembly: new Assembly(NuGetFramework.ParseFolder(file.Path[1]), file.Entry)))
            .Where(file => file.Assembly.Framework.IsSpecificFramework)
            .ToLookup(file => file.Folder, file => file.Assembly, StringComparer.Ordinal);
        if (Frameworks.Count > MaxFrameworks)
            throw new BadImageFormatException("The package has too many target frameworks.");
    }

    /// <summary>Whether it has no assemblies at all, not even one outside a framework's folder.</summary>
    public bool IsEmpty { get; }

    /// <summary>The target frameworks it has assemblies for.</summary>
    public IReadOnlyCollection<NuGetFramework> Frameworks => [.. _assemblies.SelectMany(folder => folder).Select(assembly => assembly.Framework).Distinct()];

    public void Dispose() => _archive.Dispose();

    /// <summary>The newest framework a project can target and use either package, or null when there is none.</summary>
    public static NuGetFramework? SharedFramework(PackageLibraries before, PackageLibraries after) =>
        NewestFirst(before.Frameworks.Union(after.Frameworks))
            .FirstOrDefault(framework => before.For(framework).Count > 0 && after.For(framework).Count > 0);

    /// <summary>The public API that a project targeting <paramref name="framework"/> compiles against.</summary>
    /// <exception cref="BadImageFormatException">An assembly is malformed.</exception>
    /// <exception cref="InvalidDataException">The assemblies are damaged or unpack to too much.</exception>
    public PackageApi Read(NuGetFramework framework)
    {
        var types = new Dictionary<string, ApiType>(StringComparer.Ordinal);
        var forwarded = new HashSet<string>(StringComparer.Ordinal);
        var budget = new ReadBudget();
        var room = MaxUnpackedBytes;
        foreach (var entry in For(framework))
        {
            using var assembly = new PEReader(Unpacked(entry, ref room));
            if (!assembly.HasMetadata)
                continue;

            var reader = new AssemblyApiReader(assembly.GetMetadataReader(), entry.FullName, budget);
            foreach (var type in reader.Types())
                types.TryAdd(type.Name, type);
            forwarded.UnionWith(reader.Forwarded());
        }

        return new PackageApi(types, forwarded, budget);
    }

    private IReadOnlyList<ZipArchiveEntry> For(NuGetFramework framework) =>
        Folders
            .Select(folder => Nearest(framework, _assemblies[folder]))
            .FirstOrDefault(assemblies => assemblies.Count > 0) ?? [];

    private static IReadOnlyList<ZipArchiveEntry> Nearest(NuGetFramework framework, IEnumerable<Assembly> assemblies)
    {
        var nearest = Reducer.GetNearest(framework, assemblies.Select(assembly => assembly.Framework).Distinct());
        return [.. assemblies.Where(assembly => assembly.Framework.Equals(nearest)).Select(assembly => assembly.Entry)];
    }

    /// <summary>.NET, then .NET Standard, then the rest; one for a platform, such as Android, only after the others.</summary>
    private static IEnumerable<NuGetFramework> NewestFirst(IEnumerable<NuGetFramework> frameworks) =>
        frameworks
            .OrderBy(framework => framework.HasPlatform)
            .ThenBy(framework => framework.Framework switch
            {
                FrameworkConstants.FrameworkIdentifiers.NetCoreApp => 0,
                FrameworkConstants.FrameworkIdentifiers.NetStandard => 1,
                _ => 2,
            })
            .ThenByDescending(framework => framework.Version)
            .ThenBy(framework => framework.GetShortFolderName(), StringComparer.Ordinal);

    /// <summary>The whole file in memory. The size a zip states may be a lie, so the bytes are counted.</summary>
    private static MemoryStream Unpacked(ZipArchiveEntry entry, ref long room)
    {
        var unpacked = new MemoryStream();
        using var packed = entry.Open();
        var buffer = new byte[81920];
        int read;
        while ((read = packed.Read(buffer)) > 0)
        {
            room -= read;
            if (room < 0)
                throw new InvalidDataException($"The assemblies unpack to more than {MaxUnpackedBytes} bytes.");

            unpacked.Write(buffer, 0, read);
        }

        unpacked.Position = 0;
        return unpacked;
    }

    private sealed record Assembly(NuGetFramework Framework, ZipArchiveEntry Entry);
}
