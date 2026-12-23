using System.Buffers;
using Odyssey.Abstractions.Security;

namespace Odyssey.Abstractions;

/// <summary>
/// A repository on GitHub, and the URLs of its pages. Names keep the case they were read in: GitHub ignores
/// it, and a stored URL keeps what the registry said.
/// </summary>
public sealed record GitHubRepo(string Owner, string Name)
{
    private const string NpmGitPrefix = "git+";
    private const string SshPrefix = "git@github.com:";
    private const string GitSuffix = ".git";

    private static readonly SearchValues<char> AllowedSegmentChars = SearchValues.Create(
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_.");

    /// <summary>First segments of GitHub's own pages, such as <c>github.com/topics/dotnet</c>. No account has these names.</summary>
    private static readonly HashSet<string> ReservedOwners = new(StringComparer.OrdinalIgnoreCase)
    {
        "about", "apps", "codespaces", "collections", "contact", "enterprise", "events", "explore", "features", "learn",
        "login", "marketplace", "notifications", "organizations", "orgs", "partners", "readme", "resources", "search",
        "security", "settings", "site", "solutions", "sponsors", "stars", "topics", "trending", "users",
    };

    /// <summary><c>owner/repo</c>.</summary>
    public string FullName => $"{Owner}/{Name}";

    /// <summary>The repository's <c>github.com</c> page.</summary>
    public string Url => $"https://github.com/{Owner}/{Name}";

    public string ReleasesPageUrl => $"{Url}/releases";

    /// <summary>
    /// The <c>raw.githubusercontent.com</c> URL for <paramref name="refAndPath"/> (<c>{ref}/{path}</c>).
    /// </summary>
    public string RawContentUrl(string refAndPath) => $"https://raw.githubusercontent.com/{Owner}/{Name}/{refAndPath}";

    /// <summary>
    /// The <c>github.com</c> page of the file at <paramref name="refAndPath"/> (<c>{ref}/{path}</c>).
    /// </summary>
    public string BlobUrl(string refAndPath) => $"{Url}/blob/{refAndPath}";

    /// <summary>
    /// The repository a GitHub URL names, or null when it names none. Reads HTTPS, <c>git://</c>, npm's
    /// <c>git+</c> prefix, SSH, <c>api.github.com/repos/{owner}/{repo}</c>,
    /// <c>raw.githubusercontent.com/{owner}/{repo}/...</c> and <c>owner/repo</c> shorthand.
    /// </summary>
    public static GitHubRepo? Parse(string url)
    {
        var uri = url.Trim();
        if (uri.StartsWith(NpmGitPrefix, StringComparison.OrdinalIgnoreCase))
            uri = uri[NpmGitPrefix.Length..];

        if (uri.StartsWith(SshPrefix, StringComparison.OrdinalIgnoreCase))
            return TwoSegments(uri[SshPrefix.Length..]);

        if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || IsRootedShorthand(parsed, uri))
            return TwoSegments(uri);

        if (parsed.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase))
            return ParseApiRepo(parsed);

        if (!CarriesRepoInPath(parsed.Host))
            return null;

        var segments = parsed.AbsolutePath.Trim('/').Split('/');
        return segments.Length >= 2 ? Of(segments[0], StripGitSuffix(segments[1])) : null;
    }

    /// <summary>The repository, or null unless both names keep to GitHub's grammar and the owner can be an account.</summary>
    internal static GitHubRepo? Of(string owner, string name) =>
        IsValidSegment(owner) && IsValidSegment(name) && !ReservedOwners.Contains(owner) ? new GitHubRepo(owner, name) : null;

    internal static bool IsValidSegment(string segment) =>
        segment.Length > 0
        && segment.IsUsableAsUrlPathSegment
        && !segment.AsSpan().ContainsAnyExcept(AllowedSegmentChars);

    private static bool IsRootedShorthand(Uri parsed, string text) =>
        parsed.IsFile
        && parsed.Host.Length == 0
        && !text.StartsWith("file:", StringComparison.OrdinalIgnoreCase);

    private static GitHubRepo? ParseApiRepo(Uri apiUrl)
    {
        var segments = apiUrl.AbsolutePath.Trim('/').Split('/');
        return segments.Length >= 3 && segments[0].Equals("repos", StringComparison.OrdinalIgnoreCase)
            ? Of(segments[1], segments[2])
            : null;
    }

    private static bool CarriesRepoInPath(string host) =>
        host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        || host.Equals("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase);

    private static GitHubRepo? TwoSegments(string path)
    {
        var parts = path.Trim('/').Split('/');
        return parts.Length == 2 ? Of(parts[0], StripGitSuffix(parts[1])) : null;
    }

    private static string StripGitSuffix(string repo) =>
        repo.EndsWith(GitSuffix, StringComparison.OrdinalIgnoreCase) ? repo[..^GitSuffix.Length] : repo;
}
