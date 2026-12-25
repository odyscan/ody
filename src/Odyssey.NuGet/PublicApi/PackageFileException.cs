namespace Odyssey.NuGet.PublicApi;

/// <summary>The feed gave a version's package file, but it can't be compared, now or later.</summary>
internal sealed class PackageFileException(string version, string problem, Exception inner)
    : Exception($"the package file of {version} {problem}", inner);
