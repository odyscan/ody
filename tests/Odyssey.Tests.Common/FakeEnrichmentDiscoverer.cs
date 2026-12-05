using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Tests.Common;

/// <summary>
/// Answers <see cref="Hint"/>, by default none, for <paramref name="ecosystem"/>. Records what each call was
/// handed.
/// </summary>
public sealed class FakeEnrichmentDiscoverer(string ecosystem) : IEnrichmentSourceDiscoverer
{
    public EnrichmentHint? Hint { get; set; }

    /// <summary>Thrown, as a faulted task, by the first call only.</summary>
    public Exception? FirstCallFailure { get; set; }

    public int Calls { get; private set; }

    /// <summary>The feed URL the resolver was given as the primary source.</summary>
    public string? LastPrimarySourceUrl { get; private set; }

    public AuthCredential? LastCredential { get; private set; }

    public string Ecosystem => ecosystem;

    public Task<EnrichmentHint?> DiscoverAsync(
        string integrationId, string primarySourceUrl, AuthCredential credential, CancellationToken cancellationToken)
    {
        Calls++;
        LastPrimarySourceUrl = primarySourceUrl;
        LastCredential = credential;
        return Calls == 1 && FirstCallFailure is not null
            ? Task.FromException<EnrichmentHint?>(FirstCallFailure)
            : Task.FromResult(Hint);
    }
}
