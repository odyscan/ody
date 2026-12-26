using System.Text.RegularExpressions;

namespace Odyssey.Abstractions;

/// <summary>
/// Reads and builds GitHub file, folder and changelog URLs. The repository itself is <see cref="GitHubRepo"/>.
/// </summary>
public static partial class GitHubUrl
{
    extension(Uri url)
    {
        /// <summary>
        /// The URL that serves the file a <c>github.com</c> URL names, or null when it names a page. A
        /// <c>/blob/</c> or <c>/raw/</c> URL maps to <c>raw.githubusercontent.com</c>, and a
        /// <c>/releases/download/</c> URL is returned as is. Any other host is returned unchanged.
        /// </summary>
        public string? ToGitHubFileUrl()
        {
            if (!url.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
                return url.AbsoluteUri;

            if (PageSegments(url) is not { } segments)
                return null;

            var route = segments[2].ToLowerInvariant();
            if (route is "blob" or "raw")
                return new GitHubRepo(segments[0], segments[1]).RawContentUrl(string.Join('/', segments[3..]));

            var isReleaseAsset = route == "releases"
                && segments[3].Equals("download", StringComparison.OrdinalIgnoreCase);
            return isReleaseAsset ? url.AbsoluteUri : null;
        }
    }

    /// <summary>
    /// The page a person opens for an enrichment source: the releases page for a releases API URL, the file's page for
    /// a raw file, and any other URL as it is.
    /// </summary>
    public static string SourcePage(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || GitHubRepo.Parse(url) is not { } repo)
            return url;

        return uri.Host.ToLowerInvariant() switch
        {
            "api.github.com" => repo.ReleasesPageUrl,
            "raw.githubusercontent.com" => repo.BlobUrl(string.Join('/', uri.AbsolutePath.Trim('/').Split('/')[2..])),
            _ => url,
        };
    }

    /// <summary>
    /// The <c>github.com/{owner}/{repo}/tree/HEAD/{folder}</c> page of a folder in the repository, or null
    /// when the URL names no GitHub repository or the folder is not a plain path. Every folder segment is
    /// held to the owner/repo allow-list, because the folder comes from registry metadata.
    /// </summary>
    public static string? FolderUrl(string repositoryUrl, string folder)
    {
        folder = (folder.StartsWith("./", StringComparison.Ordinal) ? folder[2..] : folder).TrimEnd('/');
        return GitHubRepo.Parse(repositoryUrl) is { } repo && IsValidPath(folder)
            ? $"{repo.Url}/tree/HEAD/{folder}"
            : null;
    }

    /// <summary>
    /// The folder a <c>github.com/{owner}/{repo}/tree/HEAD/{folder}</c> URL names, or empty. Only
    /// <c>HEAD</c> is read, because that is where the folder is probed.
    /// </summary>
    public static string TreeFolder(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || !uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        if (PageSegments(uri) is not { } segments
            || !segments[2].Equals("tree", StringComparison.OrdinalIgnoreCase)
            || segments[3] != "HEAD")
        {
            return string.Empty;
        }

        var folder = string.Join('/', segments[4..]);
        return IsValidPath(folder) ? folder : string.Empty;
    }

    private static string[]? PageSegments(Uri url)
    {
        var segments = url.AbsolutePath.Trim('/').Split('/');
        return segments.Length >= 5 && GitHubRepo.Of(segments[0], segments[1]) is not null ? segments : null;
    }

    private static bool IsValidPath(string path) => path.Split('/').All(GitHubRepo.IsValidSegment);

    /// <summary>
    /// The GitHub Markdown link in registry text most likely to be a changelog: the first
    /// <c>CHANGELOG.md</c>, else the first <c>.md</c>, or empty. Every segment is held to the owner/repo
    /// allow-list, because the URL is built from feed text.
    /// </summary>
    public static string FindLinkedChangelog(string text) =>
        BlobMarkdownLinkRegex().Matches(text)
            .Where(m => IsValidPath(m.Groups["path"].Value))
            .Select(m => m.Value)
            .OrderByDescending(link => link.EndsWith("/CHANGELOG.md", StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault() ?? string.Empty;

    [GeneratedRegex(
        @"https://github\.com/(?<path>[^/\s]+/[^/\s]+/blob/[^\s()<>\[\]""']{1,2000}?\.md)(?![\w/])",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex BlobMarkdownLinkRegex();
}
