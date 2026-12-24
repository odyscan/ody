namespace Odyssey.Abstractions.Scanner;

/// <summary>Reads the commit a registry says a package version was built from, registered under its source type.</summary>
public interface IPublishedCommitReader
{
    /// <summary>
    /// The commit recorded for <paramref name="version"/>, or null when the registry has none. It is what the publisher
    /// wrote, so it may be anything. Throws when the registry could not be read.
    /// </summary>
    Task<string?> ReadCommitAsync(SourceDescriptor registrySource, string version, CancellationToken cancellationToken);
}
