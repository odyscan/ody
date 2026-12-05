using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Orchestration.Scanning.GitHubTokens;

/// <summary>The GitHub token the developer's shell already holds, read fresh per run and never stored.</summary>
/// <remarks>
/// Same variable names as the <c>gh</c> CLI, but <c>GITHUB_TOKEN</c> first, since CI sets it; with neither set,
/// it asks <see cref="GhCliToken"/>. Without a token one scan can use up <see cref="AnonymousHourlyLimit"/>.
/// </remarks>
public static class AmbientGitHubToken
{
    public static readonly IReadOnlyList<string> VariableNames = ["GITHUB_TOKEN", "GH_TOKEN"];

    /// <summary>The variable names as messages and help text show them.</summary>
    public static readonly string VariableSummary = $"{VariableNames[0]} (or {VariableNames[1]})";

    /// <summary>GitHub REST requests an hour without a token.</summary>
    public const int AnonymousHourlyLimit = 60;

    /// <summary>GitHub REST requests an hour with one.</summary>
    public const int AuthenticatedHourlyLimit = 5_000;

    /// <summary>
    /// The first non-blank variable in <see cref="VariableNames"/> as a Bearer credential, else the token
    /// <c>gh</c> holds, else <see cref="AuthCredential.None"/>. Logs the source, never the value. A null
    /// <paramref name="environmentLookup"/> reads the process environment; <paramref name="ghCliLookup"/> lets a
    /// test skip the real <c>gh</c>. <c>gh</c> is never run from <paramref name="scannedRepository"/>'s <c>PATH</c>.
    /// </summary>
    public static async Task<AuthCredential> ReadAsync(
        Func<string, string?>? environmentLookup = null,
        ILogger? logger = null,
        Func<CancellationToken, Task<string?>>? ghCliLookup = null,
        RepositoryTrustRoot? scannedRepository = null,
        CancellationToken cancellationToken = default)
    {
        var lookup = environmentLookup ?? Environment.GetEnvironmentVariable;
        foreach (var name in VariableNames)
        {
            var value = lookup(name);
            if (string.IsNullOrWhiteSpace(value))
                continue;

            logger?.LogDebug("GitHub requests use the token in {Variable}", name);
            return new AuthCredential(value.Trim(), CredentialScheme.BearerToken);
        }

        var readGhCli = ghCliLookup ?? (token => GhCliToken.ReadAsync(scannedRepository, logger, token));
        var fromGhCli = await readGhCli(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(fromGhCli))
        {
            logger?.LogDebug(
                "GitHub requests use the token from {Source}", GhCliToken.SourceName);
            return new AuthCredential(fromGhCli.Trim(), CredentialScheme.BearerToken);
        }

        return AuthCredential.None;
    }

    extension(AuthCredential ambient)
    {
        /// <summary>
        /// This token when <paramref name="url"/> names a GitHub repository
        /// (<see cref="GitHubTokenDestinations.NamesRepository"/>), else <see cref="AuthCredential.None"/>, so the
        /// token never goes to another host. Pass a URL, never a path: <see cref="GitHubRepo.Parse"/> reads
        /// <c>/a/b</c> as owner/repo.
        /// </summary>
        public AuthCredential ForGitHubSource(string url) =>
            GitHubTokenDestinations.NamesRepository(url) ? ambient : AuthCredential.None;
    }
}
