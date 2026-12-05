using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Sees every detected version of a scan before the scanner merges them by version string, to rename ones
/// that share a string but must stay apart, such as two version streams of one API.
/// </summary>
/// <remarks>Singleton and storage-free, as the scanner is. Policy that needs stored versions belongs in an
/// <see cref="IScanDeltaProcessor"/>.</remarks>
public interface IDetectedVersionResolver
{
    /// <summary>Returns the versions to merge: the input, with any version renamed as needed, in input order.</summary>
    IReadOnlyList<VersionInfo> Resolve(IReadOnlyList<VersionInfo> versions);
}
