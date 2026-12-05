namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// The scan summary's transitive section: the pass's counts, and the ecosystems it could not read a tree for.
/// <paramref name="NoLockFile"/> lists the OSV-indexed ecosystems in scope with no lock file, so their transitive
/// packages are unknown.
/// </summary>
internal sealed record TransitiveScanSummary(TransitiveScanResult Result, IReadOnlyList<string> NoLockFile)
{
    public static TransitiveScanSummary None { get; } = new(TransitiveScanResult.None, []);
}
