using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Security.NetworkTrust;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// Sets up the handlers of every scanner and prober <see cref="HttpClient"/>. Use it on any client that
/// sends a credential to a feed-supplied URL or fetches a URL from untrusted metadata, so every client
/// gets every protection.
/// </summary>
public static class CredentialSafeHttpClientBuilderExtensions
{
    /// <summary>
    /// The response cap for a client that names none. Far above any ordinary registry document, yet small
    /// enough to stop a body meant to exhaust the process.
    /// </summary>
    public const int DefaultMaxResponseBytes = 16 * 1024 * 1024;

    /// <summary>
    /// An address is checked only when a connection opens, so this is how long an open one can outlast a change to
    /// the listed internal ranges.
    /// </summary>
    internal static readonly TimeSpan ConnectionReuseLimit = TimeSpan.FromSeconds(30);

    extension(IHttpClientBuilder builder)
    {
        /// <summary>
        /// Turns off auto-redirect and cookies, caps the body at <paramref name="maxResponseBytes"/>, and follows
        /// redirects with <see cref="CredentialRedirectHandler"/>; one without the others reopens a leak. Who named
        /// the URLs (<paramref name="namedBy"/>) and the <see cref="Tenancy"/> decide the <see cref="ScreeningLevel"/>.
        /// A client screened above the floor ignores any proxy, since a proxied connection is screened against it.
        /// </summary>
        public IHttpClientBuilder AddCredentialSafeRedirects(
            HostNamedBy namedBy,
            int maxRedirects = CredentialRedirectHandler.DefaultMaxRedirects,
            DecompressionMethods automaticDecompression = DecompressionMethods.None,
            int maxResponseBytes = DefaultMaxResponseBytes) =>
            builder.AddCredentialSafeRedirects(
                namedBy, _ => maxRedirects, automaticDecompression, maxResponseBytes);

        /// <summary>
        /// Resolves <paramref name="maxRedirects"/> from the service provider, so it can come from options.
        /// </summary>
        public IHttpClientBuilder AddCredentialSafeRedirects(
            HostNamedBy namedBy,
            Func<IServiceProvider, int> maxRedirects,
            DecompressionMethods automaticDecompression = DecompressionMethods.None,
            int maxResponseBytes = DefaultMaxResponseBytes)
        {
            builder.Services.AddPublicAddressGuard();

            return builder
                .ConfigurePrimaryHttpMessageHandler(sp =>
                {
                    var handler = new SocketsHttpHandler
                    {
                        AutomaticDecompression = automaticDecompression,

                        AllowAutoRedirect = false,

                        UseCookies = false,

                        PooledConnectionLifetime = ConnectionReuseLimit,
                    };

                    var level = namedBy.ScreeningUnder(sp.ResolveTenancy());
                    handler.ConnectCallback = PublicAddressConnectCallback.For(
                        sp.GetRequiredService<IPublicAddressGuard>(), level);

                    if (level is not ScreeningLevel.Floor)
                    {
                        handler.UseProxy = false;
                        handler.Proxy = null;
                    }

                    return handler;
                })
                .AddHttpMessageHandler(sp => new CredentialRedirectHandler(
                    sp.GetRequiredService<ILogger<CredentialRedirectHandler>>(), maxRedirects(sp)))
                .AddHttpMessageHandler(sp => new BoundedResponseHandler(
                    sp.GetRequiredService<ILogger<BoundedResponseHandler>>(), maxResponseBytes));
        }
    }

    extension(IServiceCollection services)
    {
        /// <summary>Registers the shared <see cref="IPublicAddressGuard"/>. Safe to call more than once.</summary>
        /// <remarks>
        /// Uses <c>TryAdd</c>, usually before the host's own setup runs, so a replacement guard must use
        /// <c>AddSingleton</c> or <c>Replace</c>.
        /// </remarks>
        public IServiceCollection AddPublicAddressGuard()
        {
            services.TryAddSingleton(TimeProvider.System);
            services.TryAddSingleton<IPublicAddressGuard, PublicAddressGuard>();
            return services;
        }
    }
}
