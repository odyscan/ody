namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// A package version the lock files resolve that no tracked integration covers. It is checked for advisories
/// but never tracked. <c>Identifier</c> is spelled as the first lock file that resolves it; <c>LockFiles</c> are
/// repository-relative, in ordinal order.
/// </summary>
public sealed record TransitivePackage(
    string Ecosystem,
    string Identifier,
    string Version,
    IReadOnlyList<string> LockFiles);
