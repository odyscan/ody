namespace Odyssey.Abstractions.Discovery;

public sealed class RealFileSystem : IFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    /// <summary>
    /// Reads under the manifest size limit, because config files come from the scanned repository and are
    /// as untrusted as a manifest.
    /// </summary>
    public string ReadAllText(string path) => BoundedFileRead.ReadAllText(path);
}
