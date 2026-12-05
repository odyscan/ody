namespace Odyssey.Abstractions;

public static class EcosystemExtensions
{
    extension(string ecosystem)
    {
        /// <summary>Whether this ecosystem is <paramref name="key"/>, ignoring case.</summary>
        public bool IsEcosystem(string key) =>
            string.Equals(ecosystem, key, StringComparison.OrdinalIgnoreCase);
    }

    extension(IEcosystem ecosystem)
    {
        /// <summary>
        /// True when <paramref name="sourceUrl"/> is an <c>https</c> URL on a subdomain of the ecosystem's
        /// public registry. The real feeds live on subdomains, so the bare domain, look-alike hosts, plain http
        /// and other ecosystems' registries are all private.
        /// </summary>
        internal bool IsPublicFeed(string sourceUrl) =>
            Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && ecosystem.PublicRegistryDomains.Any(domain =>
                uri.Host.EndsWith($".{domain}", StringComparison.OrdinalIgnoreCase));
    }
}
