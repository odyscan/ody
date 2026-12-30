namespace Odyssey.OpenCli.Store;

/// <summary>
/// One <c>transitive_packages</c> row: a pair the lock files resolve or a manifest declares that no integration
/// covers, written by <c>discover</c> and checked for advisories by <c>scan</c>. <paramref name="Files"/> are the
/// repository-relative files that name it. <paramref name="SourceFeedUrl"/> is the feed the repository's
/// config routes the package to; only a package on a public feed is sent to OSV.
/// </summary>
internal sealed record TransitivePackageRecord(
    string Ecosystem,
    string Identifier,
    string Version,
    IReadOnlyList<string> Files,
    string SourceFeedUrl);
