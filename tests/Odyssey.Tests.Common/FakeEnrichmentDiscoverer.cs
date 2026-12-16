using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Tests.Common;

/// <summary>
/// Answers <see cref="Hint"/>, by default none, for <paramref name="ecosystem"/>. Records what each call was
/// handed. Safe to call from several threads.
/// </summary>
public sealed class FakeEnrichmentDiscoverer(string ecosystem) : IEnrichmentSourceDiscoverer
{
    private int _calls;

    public EnrichmentHint? Hint { get; set; }

    /// <summary>Thrown, as a faulted task, by the first call only.</summary>
    public Exception? FirstCallFailure { get; set; }

    /// <summary>Awaited by every call before it answers.</summary>
    public Func<Task>? OnCall { get; set; }

    public int Calls => Volatile.Read(ref _calls);

    /// <summary>The feed URL the resolver was given as the primary source.</summary>
    public string? LastPrimarySourceUrl { get; private set; }

    public AuthCredential? LastCredential { get; private set; }

    public string Ecosystem => ecosystem;

    public async Task<EnrichmentHint?> DiscoverAsync(
        string integrationId, string primarySourceUrl, AuthCredential credential, CancellationToken cancellationToken)
    {
        var call = Interlocked.Increment(ref _calls);
        LastPrimarySourceUrl = primarySourceUrl;
        LastCredential = credential;
        if (OnCall is not null)
            await OnCall();
        if (call == 1 && FirstCallFailure is not null)
            throw FirstCallFailure;
        return Hint;
    }
}
