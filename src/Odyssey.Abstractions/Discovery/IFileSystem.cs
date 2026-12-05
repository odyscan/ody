namespace Odyssey.Abstractions.Discovery;

/// <summary>File access that tests can replace.</summary>
/// <remarks>
/// It cannot list files on purpose: discovery's one directory walk is bounded, and a listing here would
/// be a second, unbounded one.
/// </remarks>
public interface IFileSystem
{
    bool FileExists(string path);

    /// <summary>Reads the file under <see cref="ManifestBounds.MaxBytes"/>.</summary>
    /// <exception cref="InvalidOperationException">The file is over the limit.</exception>
    string ReadAllText(string path);
}
