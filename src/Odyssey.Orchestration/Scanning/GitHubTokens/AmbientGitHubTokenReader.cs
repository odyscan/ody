using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Orchestration.Scanning.GitHubTokens;

/// <summary>Reads the <see cref="AmbientGitHubToken"/> once per run, on first use.</summary>
public sealed class AmbientGitHubTokenReader(
    ILogger logger,
    Func<string, string?>? environmentLookup = null,
    Func<CancellationToken, Task<string?>>? ghCliLookup = null,
    RepositoryTrustRoot? scannedRepository = null)
{
    private readonly Lazy<Task<AuthCredential>> _credential = new(() =>
        AmbientGitHubToken.ReadAsync(environmentLookup, logger, ghCliLookup, scannedRepository));

    /// <summary>The credential for this run. The read has its own three-second deadline.</summary>
    public Task<AuthCredential> GetCredentialAsync() => _credential.Value;
}
