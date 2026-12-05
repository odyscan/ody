using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// The search order and trust gate shared by every credential reader. The developer's own config is asked
/// before the repository's, a catch-all entry (bound to no host) only after both, and the feed's host must
/// pass <see cref="CredentialTrustPolicy.Authorize"/> before the value is read. An unusable declaration for
/// the host still ends the search, so a later tier never overrides the developer's config.
/// </summary>
public sealed class FeedCredentialSearch<TTier>(
    CredentialConfigWalk<CredentialTiers<TTier>> walk,
    CredentialTrustPolicy trustPolicy,
    Func<TTier, string, CredentialDeclaration?> findForHost,
    Func<TTier, CredentialDeclaration?> findCatchAll,
    EnvironmentReferenceSyntax referenceSyntax,
    ILogger logger)
{
    /// <summary>
    /// The credential for <paramref name="feedUrl"/> from the config reachable from
    /// <paramref name="startDirectory"/>, or a refusal when the gate withheld one a config declared.
    /// <paramref name="trustRoot"/> is the repository boundary. It is required, since a "trust all" default would
    /// fail open.
    /// </summary>
    public CredentialResolution Resolve(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot)
    {
        ArgumentNullException.ThrowIfNull(trustRoot);

        if (string.IsNullOrEmpty(feedUrl) || !CredentialTrustPolicy.TryParseFeedUrl(feedUrl, logger, out var feedUri))
        {
            return CredentialResolution.NotDeclared;
        }

        var tiers = walk.Collect(startDirectory, trustRoot);
        var declared = findForHost(tiers.OutOfRepo, feedUrl)
                       ?? findForHost(tiers.InRepo, feedUrl)
                       ?? findCatchAll(tiers.OutOfRepo)
                       ?? findCatchAll(tiers.InRepo);
        if (declared is null)
        {
            return CredentialResolution.NotDeclared;
        }

        return trustPolicy.Authorize(
                feedUri, tiers.HostsNamedOutOfRepo.Contains(feedUri.IdnHost), declared.ConfigPath, logger)
            is { } denial
            ? CredentialResolution.Refused(denial)
            : CredentialResolution.Declared(declared.Build());
    }

    /// <summary>
    /// The credential the developer's own config declares for <paramref name="feedUrl"/>, for a person to
    /// accept or decline, or null. Never from the repository or a catch-all, because the result is stored
    /// and replayed. The person decides instead of the host gate, but a plain-http feed gets no suggestion.
    /// </summary>
    public SuggestedCredential? Suggest(string startDirectory, string feedUrl, RepositoryTrustRoot trustRoot)
    {
        ArgumentNullException.ThrowIfNull(trustRoot);

        if (!SuggestedCredential.MayBeOfferedFor(feedUrl, logger))
        {
            return null;
        }

        return findForHost(walk.Collect(startDirectory, trustRoot).OutOfRepo, feedUrl) is { } declared
            ? SuggestedCredential.From(declared.Build(), declared.ConfigPath, declared.Value, referenceSyntax)
            : null;
    }
}
