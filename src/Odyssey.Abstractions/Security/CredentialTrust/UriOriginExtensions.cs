namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// The one definition of "same origin", shared by <see cref="CredentialRedirectHandler"/> and
/// <see cref="AuthCredentialScopeExtensions"/> so they agree on what leaves the feed.
/// </summary>
public static class UriOriginExtensions
{
    extension(string? url)
    {
        /// <summary>
        /// Whether <paramref name="newUrl"/> has another origin (scheme, host and port) than <paramref name="url"/>, so
        /// a credential bound to one must not go to the other. A port change counts, since it reaches another service.
        /// True when either is not absolute.
        /// </summary>
        public bool OriginChangedTo(string? newUrl) =>
            !(Uri.TryCreate(url, UriKind.Absolute, out var oldUri)
              && Uri.TryCreate(newUrl, UriKind.Absolute, out var newUri)
              && oldUri.IsSameOriginAs(newUri));
    }

    extension(Uri uri)
    {
        /// <summary>
        /// Whether both share a scheme, host and port, ignoring case. An explicit <c>:443</c> equals the
        /// default HTTPS port. A relative <see cref="Uri"/> has no origin, so the answer is false.
        /// </summary>
        public bool IsSameOriginAs(Uri other)
        {
            ArgumentNullException.ThrowIfNull(uri);
            ArgumentNullException.ThrowIfNull(other);

            if (!uri.IsAbsoluteUri || !other.IsAbsoluteUri)
                return false;

            return string.Equals(uri.Scheme, other.Scheme, StringComparison.OrdinalIgnoreCase)
                && string.Equals(uri.Host, other.Host, StringComparison.OrdinalIgnoreCase)
                && uri.Port == other.Port;
        }

        /// <summary>
        /// Whether the URI is an absolute <c>http</c> or <c>https</c> URL, the only schemes a
        /// scanner may fetch. Connect-time screening never sees a <c>file://</c> target, so check this first.
        /// </summary>
        public bool IsHttpOrHttps()
        {
            ArgumentNullException.ThrowIfNull(uri);

            return uri.IsAbsoluteUri
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        /// <summary>
        /// The scheme, host and port, never the userinfo. Use it for logs instead of
        /// <see cref="UriPartial.Authority"/>, which includes <c>user:password@</c>.
        /// </summary>
        public string ToCredentialSafeOrigin()
        {
            ArgumentNullException.ThrowIfNull(uri);

            return uri.IsAbsoluteUri
                ? uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)
                : string.Empty;
        }
    }
}
