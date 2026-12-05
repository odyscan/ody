using Odyssey.Abstractions;

namespace Odyssey.Orchestration.Scanning.GitHubTokens;

/// <summary>
/// Which sources a GitHub token may be sent with. A developer's own token may read any GitHub source, a private
/// changelog included.
/// </summary>
public static class GitHubTokenDestinations
{
    /// <summary>
    /// <paramref name="url"/> names a GitHub repository. Pass a URL, never a path: <see cref="GitHubRepo.Parse"/>
    /// reads <c>/a/b</c> as owner/repo.
    /// </summary>
    public static bool NamesRepository(string url) => GitHubRepo.Parse(url) is not null;
}
