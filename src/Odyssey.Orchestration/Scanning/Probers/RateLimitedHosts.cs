using System.Collections.Concurrent;
using Odyssey.Orchestration.Enrichers;

namespace Odyssey.Orchestration.Scanning.Probers;

/// <summary>
/// The hosts that rate-limited a source lookup, each until the time it stated, or for <see cref="DefaultWait"/>
/// when it gave none. One per process, shared by every handler the client factory builds, since it rotates them:
/// these hosts limit by address, not by tenant. Requests with a token are limited apart, as GitHub counts them apart.
/// </summary>
internal sealed class RateLimitedHosts(TimeProvider clock)
{
    /// <summary>Long enough to outlast one scan's lookups, short enough that a long-running host recovers.</summary>
    internal static readonly TimeSpan DefaultWait = TimeSpan.FromMinutes(10);

    /// <summary>A host saying 0 would be asked again at once by every lookup still running.</summary>
    internal static readonly TimeSpan MinWait = TimeSpan.FromMinutes(1);

    /// <summary>A long-running process must not stop asking a host for good on one answer.</summary>
    internal static readonly TimeSpan MaxWait = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<(string Host, bool WithToken), DateTimeOffset> _until = new();

    public bool IsLimited(HttpRequestMessage request) => _until.TryGetValue(KeyOf(request), out var until) && until > clock.GetUtcNow();

    /// <summary>Parks the host of <paramref name="request"/>, keeping a later deadline an earlier answer set.</summary>
    public void Limit(HttpRequestMessage request, HttpResponseMessage answer)
    {
        var now = clock.GetUtcNow();
        var wait = (answer.RetryAfterHint(clock) ?? now + DefaultWait) - now;
        var until = now + Clamp(wait);
        _until.AddOrUpdate(KeyOf(request), until, (_, current) => current > until ? current : until);
    }

    private static (string Host, bool WithToken) KeyOf(HttpRequestMessage request) =>
        (request.RequestUri!.IdnHost, request.Headers.Authorization is not null);

    private static TimeSpan Clamp(TimeSpan wait) =>
        wait < MinWait ? MinWait : wait > MaxWait ? MaxWait : wait;
}
