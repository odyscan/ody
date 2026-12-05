using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>Decides whether a feed's host may get a credential, before any config value becomes one.</summary>
/// <remarks>
/// Config inside the repository may route a feed but never introduce a credentialed host. A host is
/// trusted when config outside the repository names it or the user lists it.
/// </remarks>
public sealed class CredentialTrustPolicy(CredentialHostAllowlist allowlist)
{
    /// <summary>
    /// Parses the feed URL before the gate. A relative URL warns and returns false, so the feed is scanned
    /// anonymously rather than failing the scan.
    /// </summary>
    internal static bool TryParseFeedUrl(string feedUrl, ILogger? logger, out Uri feedUri)
    {
        if (Uri.TryCreate(feedUrl, UriKind.Absolute, out var parsed))
        {
            feedUri = parsed;
            return true;
        }

        logger?.LogWarning(
            "Feed URL '{Feed}' is not an absolute URL; scanning the feed without a credential.",
            feedUrl.ToCredentialSafeUrl());
        feedUri = null!;
        return false;
    }

    /// <summary>
    /// Applies the gate. A denial is warned about, counted and returned; <see langword="null"/> means the
    /// feed may carry a credential. Every credential reader goes through here.
    /// </summary>
    internal CredentialDenial? Authorize(
        Uri feedUri, bool declaredOutOfRepo, string declaringConfigPath, ILogger? logger)
    {
        var reason = Evaluate(feedUri, declaredOutOfRepo);
        if (reason == CredentialTrustDenial.None)
        {
            return null;
        }

        OdysseyMetrics.CredentialResolveDenials.Add(
            1, new KeyValuePair<string, object?>("outcome", reason.MetricOutcome));

        var denial = new CredentialDenial(feedUri.IdnHost, declaringConfigPath, reason);

        logger?.LogWarning(
            "Not sending the credential from '{ConfigFile}' to '{Host}': {Reason}. "
            + "Scanning the feed without it.",
            denial.DeclaringConfigPath, denial.Host, denial.Reason.Description);

        return denial;
    }

    /// <summary>
    /// Why <paramref name="feedUri"/> may not carry a credential, or <see cref="CredentialTrustDenial.None"/>.
    /// Pure; <see cref="Authorize"/> logs and counts. <paramref name="declaredOutOfRepo"/> says whether config
    /// outside the repository named this host.
    /// </summary>
    internal CredentialTrustDenial Evaluate(Uri feedUri, bool declaredOutOfRepo)
    {
        ArgumentNullException.ThrowIfNull(feedUri);

        if (!feedUri.IsHttpOrHttps())
        {
            return CredentialTrustDenial.UnsupportedScheme;
        }

        if (!declaredOutOfRepo && !allowlist.Allows(feedUri.IdnHost, feedUri.Port))
            return CredentialTrustDenial.UntrustedHost;

        if (feedUri.Scheme == Uri.UriSchemeHttp
            && !feedUri.IsLoopback
            && !allowlist.PermitsCleartext(feedUri.IdnHost, feedUri.Port))
        {
            return CredentialTrustDenial.InsecureScheme;
        }

        return CredentialTrustDenial.None;
    }
}
