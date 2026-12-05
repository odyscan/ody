namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>Splits a credential out of a URL's <c>user:password@</c>, so the URL can be stored without it.</summary>
public static class UrlCredentialExtensions
{
    extension(string url)
    {
        /// <summary>
        /// <paramref name="url"/> without its credential. Compare feeds on this, since a URL with and without
        /// a credential is the same feed.
        /// </summary>
        public string RoutingUrl
        {
            get
            {
                url.TrySplitCredential(out var routingUrl, out _, out _);
                return routingUrl;
            }
        }

        /// <summary>Whether <paramref name="url"/> carries a <c>user:password@</c> credential.</summary>
        public bool CarriesUserInfoCredential => url.TrySplitCredential(out _, out _, out _);

        /// <summary>
        /// Splits <paramref name="url"/> into the URL without userinfo and the percent-decoded credential; false, with
        /// <paramref name="routingUrl"/> unchanged, when there is none. Only userinfo with a colon is a credential. An
        /// empty secret (<c>user:@host</c>) still splits, so a caller can refuse it; <paramref name="username"/> is
        /// empty for the <c>:token@</c> form PAT feeds use.
        /// </summary>
        internal bool TrySplitCredential(out string routingUrl, out string username, out string secret)
        {
            routingUrl = url;
            username = string.Empty;
            secret = string.Empty;

            if (string.IsNullOrEmpty(url) ||
                !CredentialSafeUrlExtensions.TryLocateUserInfo(url, out var start, out var atIndex))
            {
                return false;
            }

            var userInfo = url.AsSpan(start, atIndex - start);
            var colon = userInfo.IndexOf(':');
            if (colon < 0)
            {
                return false;
            }

            routingUrl = string.Concat(url.AsSpan(0, start), url.AsSpan(atIndex + 1));
            username = Decode(userInfo[..colon]);
            secret = Decode(userInfo[(colon + 1)..]);
            return true;
        }
    }

    private static string Decode(ReadOnlySpan<char> value) =>
        value.IsEmpty ? string.Empty : Uri.UnescapeDataString(value.ToString());
}
