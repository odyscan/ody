namespace Odyssey.Abstractions.Discovery;

/// <summary>Lists and reads the files discovery scans, wherever they live.</summary>
public interface IDiscoveryFileProvider
{
    /// <summary>Every file key in the source. Keys are opaque, such as absolute local paths.</summary>
    Task<IReadOnlyList<string>> EnumerateFilesAsync(CancellationToken ct = default);

    Task<string> ReadAllTextAsync(string fileKey, CancellationToken ct = default);

    /// <summary>The path to show for a file key, relative to the scanned root.</summary>
    string GetRelativePath(string fileKey);
}
