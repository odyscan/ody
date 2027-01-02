using System.Net;
using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <inheritdoc />
public sealed class PublicAddressGuard(
    ILogger<PublicAddressGuard> logger,
    TimeProvider timeProvider,
    Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null,
    IInternalScanTargetsSource? internalScanTargets = null) : IPublicAddressGuard
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The most lookups cached. Hosts come from untrusted input, so the cap stops the cache growing forever.
    /// A real scan uses a handful.
    /// </summary>
    internal const int MaxCacheEntries = 1024;

    private static readonly IReadOnlyList<IPAddress> NoAddresses = [];

    private readonly ExpiringCache<string, IReadOnlyList<IPAddress>> _cache = new(
        "Address-screening", CacheDuration, MaxCacheEntries, logger, timeProvider, StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolver =
        resolver ?? ((host, ct) => Dns.GetHostAddressesAsync(host, ct));
    private readonly IInternalScanTargetsSource _internalScanTargets = internalScanTargets ?? InternalScanTargets.None;

    /// <inheritdoc/>
    public async ValueTask<AddressScreeningVerdict> ScreenAsync(
        string host,
        ScreeningLevel level,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(host))
            return new AddressScreeningVerdict(AddressScreeningOutcome.Blocked, NoAddresses);

        if (IPAddress.TryParse(host, out var literal))
            return Classify(host, [literal], level);

        if (!_cache.TryGet(host, out var addresses))
        {
            var resolved = await ResolveAsync(host, cancellationToken);

            if (resolved is null)
                return new AddressScreeningVerdict(AddressScreeningOutcome.ResolutionFailed, NoAddresses);

            _cache.Set(host, resolved);
            addresses = resolved;
        }

        return Classify(host, addresses, level);
    }

    /// <inheritdoc/>
    public async ValueTask<bool> SurvivesScreeningAsync(
        string url,
        ScreeningLevel level,
        CancellationToken cancellationToken)
        => await this.ScreenUrlAsync(url, level, cancellationToken) is AddressScreeningOutcome.Allowed;

    /// <summary>
    /// The addresses <paramref name="host"/> resolves to, or <see langword="null"/> when the lookup failed.
    /// </summary>
    private async ValueTask<IReadOnlyList<IPAddress>?> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        try
        {
            return await _resolver(host, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Could not resolve '{Host}' for the address check; not connecting.", host);
            return null;
        }
    }

    private AddressScreeningVerdict Classify(
        string host,
        IReadOnlyList<IPAddress> addresses,
        ScreeningLevel level)
    {
        if (addresses.Count == 0)
        {
            logger.LogWarning("Refusing '{Host}': it resolved to no addresses.", host);
            return new AddressScreeningVerdict(AddressScreeningOutcome.Blocked, NoAddresses);
        }

        var listed = _internalScanTargets.Current;
        if (addresses.FirstOrDefault(ip => level.Refuses(ip, listed)) is { } refused)
        {
            if (refused.IsAlwaysRefused())
                logger.LogWarning("Refusing '{Host}': it resolves to an address no deployment may reach.", host);
            else
                logger.LogWarning("Refusing '{Host}': it resolves to a non-public address.", host);

            return new AddressScreeningVerdict(AddressScreeningOutcome.Blocked, NoAddresses);
        }

        return new AddressScreeningVerdict(AddressScreeningOutcome.Allowed, addresses);
    }
}
