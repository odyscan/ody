namespace Odyssey.OpenCli.Store;

/// <summary>
/// One <c>transitive_packages</c> row: a pair the lock files resolve that no integration covers, written by
/// <c>discover</c> and checked for advisories by <c>scan</c>. <paramref name="LockFiles"/> are the
/// repository-relative lock files that resolve it. <paramref name="SourceFeedUrl"/> is the feed the repository's
/// config routes the package to; only a package on a public feed is sent to OSV.
/// </summary>
internal sealed record TransitivePackageRecord(
    string Ecosystem,
    string Identifier,
    string Version,
    IReadOnlyList<string> LockFiles,
    string SourceFeedUrl);
