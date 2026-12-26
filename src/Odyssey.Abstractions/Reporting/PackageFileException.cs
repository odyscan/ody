namespace Odyssey.Abstractions.Reporting;

/// <summary>The registry gave a version's package file, but it can't be compared, now or later.</summary>
public sealed class PackageFileException(string version, string problem, Exception inner)
    : Exception($"the package file of {version} {problem}", inner)
{
    /// <summary>The limit on one version's package file.</summary>
    public const int MaxPackageBytes = 100 * 1024 * 1024;

    public static PackageFileException TooBig(string version, Exception inner) =>
        new(version, $"is over {MaxPackageBytes / (1024 * 1024)} MB", inner);

    /// <summary>Reads a package anyone may have made, in which any value may be wrong.</summary>
    /// <exception cref="PackageFileException">Reading it failed.</exception>
    public static T Guard<T>(string version, Func<T> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            return read();
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            throw new PackageFileException(version, "could not be read", ex);
        }
    }
}
