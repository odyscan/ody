using System.Collections.Concurrent;
using Odyssey.Abstractions;

namespace Odyssey.Orchestration.Scanning.Probers;

/// <summary>
/// The hosts that answered a source lookup with 429, each until its <c>Retry-After</c>, or <see cref="DefaultWait"/>
/// when it gave none. One per process, shared by every handler the client factory builds, since it rotates them:
/// these hosts limit by address, not by tenant.
/// </summary>
internal sealed class RateLimitedHosts(TimeProvider clock)
{
    /// <summary>Long enough to outlast one scan's lookups, short enough that a long-running host recovers.</summary>
    internal static readonly TimeSpan DefaultWait = TimeSpan.FromMinutes(10);

    /// <summary>A host saying 0 would be asked again at once by every lookup still running.</summary>
    internal static readonly TimeSpan MinWait = TimeSpan.FromMinutes(1);

    /// <summary>A long-running process must not stop asking a host for good on one answer.</summary>
    internal static readonly TimeSpan MaxWait = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _until = new(StringComparer.OrdinalIgnoreCase);

    public bool IsLimited(string host) => _until.TryGetValue(host, out var until) && until > clock.GetUtcNow();

    /// <summary>Parks <paramref name="host"/>, keeping a later deadline an earlier answer set.</summary>
    public void Limit(string host, HttpResponseMessage answer)
    {
        var now = clock.GetUtcNow();
        var wait = (answer.RetryAfterInstant(clock) ?? now + DefaultWait) - now;
        var until = now + Clamp(wait);
        _until.AddOrUpdate(host, until, (_, current) => current > until ? current : until);
    }

    private static TimeSpan Clamp(TimeSpan wait) =>
        wait < MinWait ? MinWait : wait > MaxWait ? MaxWait : wait;
}
