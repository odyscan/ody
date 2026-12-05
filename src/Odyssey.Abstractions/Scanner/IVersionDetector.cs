namespace Odyssey.Abstractions.Scanner;

/// <summary>Finds the versions a single source offers.</summary>
public interface IVersionDetector
{
    /// <summary>
    /// The versions the source offers, in any order, and whether the list is complete; the caller removes duplicates
    /// and sorts. Each says through <see cref="VersionInfo.IsRestatementCandidate"/> whether it is new. Throw on
    /// transient errors (network, 5xx, timeouts) so the caller retries and counts them; return an empty list for a 404
    /// or no versions, with <see cref="VersionDetection.Enumerated"/> telling those apart.
    /// </summary>
    Task<VersionDetection> DetectVersionsAsync(
        SourceDescriptor source,
        ScanContext context,
        CancellationToken cancellationToken);
}
