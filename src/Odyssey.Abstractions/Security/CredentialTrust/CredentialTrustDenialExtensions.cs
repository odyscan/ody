namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>How a denial is worded and counted, so the warning and the end-of-scan report say the same thing.</summary>
public static class CredentialTrustDenialExtensions
{
    extension(CredentialTrustDenial reason)
    {
        /// <summary>The denial in words, for the warning the gate logs and the report the scan writes.</summary>
        public string Description => reason switch
        {
            CredentialTrustDenial.UntrustedHost =>
                "the host is named only by configuration inside the scanned repository",
            CredentialTrustDenial.InsecureScheme =>
                "a credential is not sent over http unless the host is allowlisted as 'http://host'",
            CredentialTrustDenial.UnsupportedScheme =>
                "a credential is only ever sent over http or https",
            _ => "the credential trust policy declined it",
        };

        public string MetricOutcome => reason switch
        {
            CredentialTrustDenial.UntrustedHost => CredentialTrustDenialReasons.UntrustedHost,
            CredentialTrustDenial.InsecureScheme => CredentialTrustDenialReasons.InsecureScheme,
            CredentialTrustDenial.UnsupportedScheme => CredentialTrustDenialReasons.UnsupportedScheme,
            _ => "unknown",
        };

        /// <summary>
        /// The allowlist entry that lifts this denial for <paramref name="host"/>, or empty when none can. An
        /// untrusted host needs the bare name; a host denied for its scheme needs the <c>http://</c> form.
        /// </summary>
        public string TrustEntryFor(string host) => reason switch
        {
            CredentialTrustDenial.UntrustedHost => AsEntryHost(host),
            CredentialTrustDenial.InsecureScheme => $"{Uri.UriSchemeHttp}://{AsEntryHost(host)}",
            _ => string.Empty,
        };
    }

    private static string AsEntryHost(string host) =>
        host.Contains(':', StringComparison.Ordinal) ? $"[{host}]" : host;
}
