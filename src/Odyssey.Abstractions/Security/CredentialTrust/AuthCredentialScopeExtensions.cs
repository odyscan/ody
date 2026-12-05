using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Telemetry;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// Limits a credential to the origin that configured it, so a feed-supplied URL on another host never gets
/// the secret. <see cref="CredentialRedirectHandler"/> then keeps it from following a redirect off-origin.
/// </summary>
public static class AuthCredentialScopeExtensions
{
    extension(AuthCredential credential)
    {
        /// <summary>
        /// This credential when <paramref name="target"/> shares the origin of <paramref name="origin"/>, a URL at the
        /// credential's home, else <see cref="AuthCredential.None"/>. Each downgrade is logged and counted: a missing
        /// or relative URL warns; going off-origin is routine, since release notes often live elsewhere, so it logs at
        /// debug.
        /// </summary>
        internal AuthCredential ScopedTo(Uri? target, Uri? origin, ILogger logger)
        {
            ArgumentNullException.ThrowIfNull(credential);
            ArgumentNullException.ThrowIfNull(logger);

            if (credential.IsAnonymous)
                return credential;

            if (origin is null || !origin.IsAbsoluteUri)
            {
                logger.LogWarning(
                    "Request to {TargetHost} has no trusted origin for its credential; sending it without the credential",
                    TargetHostOf(target));
                RecordDenial(DenialOutcomes.NoOrigin);
                return AuthCredential.None;
            }

            if (target is null || !target.IsAbsoluteUri)
            {
                logger.LogWarning(
                    "Request target is not an absolute URL; sending it without the credential");
                RecordDenial(DenialOutcomes.InvalidTarget);
                return AuthCredential.None;
            }

            if (target.SendsACredentialInTheClear())
            {
                logger.LogWarning(
                    "Request to {TargetHost} is not https and does not go to the operator's own " +
                    "network; sending it without the credential",
                    target.Host);
                RecordDenial(DenialOutcomes.Cleartext);
                return AuthCredential.None;
            }

            if (target.IsSameOriginAs(origin))
                return credential;

            logger.LogDebug(
                "Request goes to {TargetHost}, not the credential's origin {OriginHost}; sending it without the credential",
                target.Host, origin.Host);
            RecordDenial(DenialOutcomes.OffOrigin);
            return AuthCredential.None;
        }
    }

    extension(Uri uri)
    {
        /// <summary>
        /// Whether a credential sent here would cross a network the user does not own: anything but <c>https</c>,
        /// unless the host is loopback or a literal internal address, so <c>http://10.20.0.5</c> still works. A DNS
        /// name counts as public even if it resolves internally, since this runs before any lookup.
        /// </summary>
        public bool SendsACredentialInTheClear()
        {
            ArgumentNullException.ThrowIfNull(uri);

            if (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback)
                return false;

            return !IPAddress.TryParse(uri.IdnHost, out var address) || !address.IsInternalAddress();
        }
    }

    extension(HttpRequestMessage request)
    {
        /// <summary>Applies <paramref name="credential"/> to this request, limited by <see cref="ScopedTo"/>.</summary>
        public void AttachScopedCredential(AuthCredential credential, Uri? origin, ILogger logger)
            => credential.ScopedTo(request.RequestUri, origin, logger).ApplyTo(request);
    }

    private static string TargetHostOf(Uri? target) =>
        target is { IsAbsoluteUri: true } ? target.Host : UnparsableHost;

    private static void RecordDenial(string outcome)
    {
        OdysseyMetrics.CredentialAttachDenials.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
        Activity.Current?.SetTag("credential.attach.denied", true);
    }

    private const string UnparsableHost = "(unparsable)";

    private static class DenialOutcomes
    {
        public const string NoOrigin = "no_origin";
        public const string InvalidTarget = "invalid_target";
        public const string OffOrigin = "off_origin";
        public const string Cleartext = "cleartext";
    }
}
