using System.Collections.Concurrent;
using Odyssey.Abstractions;

namespace Odyssey.Orchestration.Scanning.Probers;

/// <summary>
/// The hosts that answered a source lookup with 429, each until its <c>Retry-After</c>, or <see cref="DefaultWait"/>
/// when it gave none. Shared by every handler the client factory builds, since it rotates them.
/// </summary>
internal sealed class RateLimitedHosts(TimeProvider clock)
{
    /// <summary>Long enough to outlast one scan's lookups, short enough that a long-running host recovers.</summary>
    internal static readonly TimeSpan DefaultWait = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _until = new(StringComparer.OrdinalIgnoreCase);

    public bool IsLimited(string host) => _until.TryGetValue(host, out var until) && until > clock.GetUtcNow();

    public void Limit(string host, HttpResponseMessage answer) =>
        _until[host] = answer.RetryAfterInstant(clock) ?? clock.GetUtcNow() + DefaultWait;
}
