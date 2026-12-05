namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// Strips credentials such as <c>https://user:token@nexus.corp/</c> or <c>?api-key=…</c> from a URL before it
/// reaches a log or a trace, where a secret would outlive the scan.
/// </summary>
public static class CredentialSafeUrlExtensions
{
    private static readonly string[] SecretParameterMarkers =
    [
        "token", "key", "secret", "password", "pwd", "sig", "auth", "credential", "code", "sas"
    ];

    private const string RedactedValue = "REDACTED";

    extension(string url)
    {
        /// <summary>
        /// The URL without its <c>user:password@</c> and with secret query values replaced; the rest is kept for
        /// diagnosis. Null or empty comes back as is, since this runs inside <c>catch</c> blocks. Works on the text,
        /// since <see cref="Uri"/> cannot parse the worst cases, such as a password with an unescaped <c>@</c>.
        /// </summary>
        public string ToCredentialSafeUrl() =>
            string.IsNullOrEmpty(url) ? url : RedactPairSecrets(RedactUserInfo(url));

        /// <summary>
        /// Whether <paramref name="url"/> has a secret <c>key=value</c> pair in its query or fragment, whatever
        /// its value. Comparing a URL with its redaction would miss an already redacted <c>?token=REDACTED</c>.
        /// </summary>
        public bool CarriesPairCredential =>
            !string.IsNullOrEmpty(url) && HasSecretPair(url);
    }

    private static bool HasSecretPair(string url)
    {
        var (queryStart, queryEnd, fragmentStart) = LocateParameterRegions(url);

        return (fragmentStart >= 0 && HasSecretPairIn(url.AsSpan(fragmentStart + 1)))
            || (queryStart >= 0 && HasSecretPairIn(url.AsSpan(queryStart + 1, queryEnd - queryStart - 1)));
    }

    private static (int QueryStart, int QueryEnd, int FragmentStart) LocateParameterRegions(string url)
    {
        var fragmentStart = url.IndexOf('#');

        var queryStart = url.IndexOf('?');
        if (fragmentStart >= 0 && queryStart > fragmentStart)
            queryStart = -1;

        return (queryStart, fragmentStart < 0 ? url.Length : fragmentStart, fragmentStart);
    }

    private static bool HasSecretPairIn(ReadOnlySpan<char> region)
    {
        if (!region.Contains('=') || !ContainsSecretMarker(region))
            return false;

        foreach (var pair in region.Split('&'))
        {
            var key = region[pair];
            var separator = key.IndexOf('=');
            if (separator > 0 && ContainsSecretMarker(key[..separator]))
                return true;
        }

        return false;
    }

    private static string RedactUserInfo(string url) =>
        TryLocateUserInfo(url, out var start, out var atIndex)
            ? string.Concat(url.AsSpan(0, start), url.AsSpan(atIndex + 1))
            : url;

    /// <summary>
    /// Finds the userinfo: it is <c>url[start..atIndex]</c>, ending at the <c>@</c>. Only text before <c>://</c> or a
    /// leading <c>//</c> is kept as a scheme. Shared with <see cref="UrlCredentialExtensions"/>, so splitting and
    /// redaction agree.
    /// </summary>
    internal static bool TryLocateUserInfo(string url, out int start, out int atIndex)
    {
        start = 0;
        atIndex = -1;

        var schemeDelimiter = url.IndexOf(Uri.SchemeDelimiter, StringComparison.Ordinal);
        var authorityStart =
            schemeDelimiter >= 0 ? schemeDelimiter + Uri.SchemeDelimiter.Length
            : url.StartsWith("//", StringComparison.Ordinal) ? 2
            : 0;

        if (authorityStart >= url.Length)
            return false;

        var rest = url.AsSpan(authorityStart);
        var authorityLength = rest.IndexOfAny('/', '?', '#');
        var authority = authorityLength >= 0 ? rest[..authorityLength] : rest;

        var at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            start = authorityStart;
            atIndex = authorityStart + at;
            return true;
        }

        if (!EndsInsideUnterminatedUserInfo(authority))
            return false;

        var separator = LastUserInfoSeparator(rest);
        if (separator < 0)
            return false;

        start = authorityStart;
        atIndex = authorityStart + separator;
        return true;
    }

    private static bool EndsInsideUnterminatedUserInfo(ReadOnlySpan<char> authority)
    {
        if (!authority.IsEmpty && authority[0] == '[')
            return false;

        var colon = authority.LastIndexOf(':');
        if (colon < 0)
            return false;

        var tail = authority[(colon + 1)..];
        if (tail.IsEmpty)
            return false;

        foreach (var c in tail)
        {
            if (!char.IsAsciiDigit(c))
                return true;
        }

        return false;
    }

    private static int LastUserInfoSeparator(ReadOnlySpan<char> rest)
    {
        var fallback = rest.LastIndexOf('@');

        for (var i = fallback; i >= 0; i = rest[..i].LastIndexOf('@'))
        {
            var after = rest[(i + 1)..];
            var hostLength = after.IndexOfAny('/', '?', '#');
            var host = hostLength >= 0 ? after[..hostLength] : after;

            if (LooksLikeHost(host))
                return i;
        }

        return fallback;
    }

    private static bool LooksLikeHost(ReadOnlySpan<char> host) =>
        !host.IsEmpty
        && host.IndexOfAny(' ', '\t', '@') < 0
        && (host.Contains('.') || host[0] == '[' || host.Equals("localhost", StringComparison.OrdinalIgnoreCase));

    private static string RedactPairSecrets(string url)
    {
        var (queryStart, queryEnd, fragmentStart) = LocateParameterRegions(url);

        if (fragmentStart >= 0)
            url = RedactPairsIn(url, fragmentStart + 1, url.Length);

        if (queryStart >= 0)
            url = RedactPairsIn(url, queryStart + 1, queryEnd);

        return url;
    }

    private static string RedactPairsIn(string url, int start, int end)
    {
        if (end <= start || !HasSecretPairIn(url.AsSpan(start, end - start)))
            return url;

        var pairs = url[start..end].Split('&');

        for (var i = 0; i < pairs.Length; i++)
        {
            var separator = pairs[i].IndexOf('=');
            if (separator <= 0)
                continue;

            var key = pairs[i][..separator];
            if (ContainsSecretMarker(key))
                pairs[i] = $"{key}={RedactedValue}";
        }

        return string.Concat(url.AsSpan(0, start), string.Join('&', pairs), url.AsSpan(end));
    }

    private static bool ContainsSecretMarker(ReadOnlySpan<char> text)
    {
        foreach (var marker in SecretParameterMarkers)
        {
            if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
