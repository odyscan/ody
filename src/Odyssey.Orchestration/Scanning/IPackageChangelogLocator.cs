using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Finds the changelog a published package ships, registered under its registry's source type.</summary>
internal interface IPackageChangelogLocator
{
    /// <summary>
    /// The URL of the changelog inside <paramref name="registrySource"/>'s package as published at
    /// <paramref name="version"/>, or null when it ships none or cannot be read anonymously. Throws when the lookup failed.
    /// </summary>
    Task<string?> FindAsync(SourceDescriptor registrySource, string version, CancellationToken cancellationToken);
}
