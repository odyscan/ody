namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// A package version the lock files resolve, or a manifest declares, that no tracked integration covers. It is
/// checked for advisories but never tracked. <c>Identifier</c> is spelled as the first file that names it, lock files
/// first; <c>Files</c> are those files, declaring manifests included, repository-relative and in ordinal order.
/// </summary>
public sealed record TransitivePackage(
    string Ecosystem,
    string Identifier,
    string Version,
    IReadOnlyList<string> Files);
