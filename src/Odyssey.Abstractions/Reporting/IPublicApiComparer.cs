using Odyssey.Abstractions.Scanner;

namespace Odyssey.Abstractions.Reporting;

/// <summary>Compares the public API of a package's two versions by downloading both from the registry.</summary>
public interface IPublicApiComparer : IEcosystemKeyed
{
    /// <summary>
    /// What the newer version removed or marked obsolete, or null when <paramref name="registrySource"/> does not serve
    /// both packages. A name it cannot follow is left out, never reported as removed. Throws when a download fails.
    /// </summary>
    Task<PublicApiComparison?> CompareAsync(
        SourceDescriptor registrySource, string fromVersion, string toVersion, CancellationToken cancellationToken);
}
