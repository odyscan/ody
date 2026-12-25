using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.Enrichers;

/// <summary>
/// Keeps each token under the 900 API requests a minute GitHub allows, since several packages and versions are looked
/// up at once. Past that, GitHub refuses every request for a while and the versions lose their notes.
/// </summary>
internal sealed class GitHubPace(TimeProvider clock)
{
    /// <summary>Under 900, to leave room for the few requests that are not paced.</summary>
    internal const int RequestsPerMinute = 800;

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly Dictionary<AuthCredential, SentRequests> _sent = [];

    private readonly Lock _lock = new();

    /// <summary>Waits until <paramref name="credential"/> may send its next request.</summary>
    public async Task WaitAsync(AuthCredential credential, CancellationToken cancellationToken)
    {
        var wait = Reserve(credential);
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, clock, cancellationToken);
    }

    /// <summary>
    /// Takes the next free moment to send a request, and says how far off it is. Without a token there is no wait: GitHub
    /// allows 60 such requests an hour, so a pace a minute saves nothing.
    /// </summary>
    internal TimeSpan Reserve(AuthCredential credential)
    {
        if (credential.IsAnonymous)
            return TimeSpan.Zero;

        lock (_lock)
        {
            var now = clock.GetUtcNow();
            if (!_sent.TryGetValue(credential, out var sent))
            {
                ForgetIdleTokens(now);
                _sent[credential] = sent = new SentRequests();
            }

            return sent.Add(now) - now;
        }
    }

    private void ForgetIdleTokens(DateTimeOffset now)
    {
        foreach (var (credential, sent) in _sent)
        {
            if (sent.Last + Minute <= now)
                _sent.Remove(credential);
        }
    }

    /// <summary>When one token's requests of the last minute were sent, or will be.</summary>
    private sealed class SentRequests
    {
        private readonly Queue<DateTimeOffset> _times = new();

        public DateTimeOffset Last { get; private set; }

        /// <summary>Adds a request at the first moment that has room for it, from <paramref name="now"/> on.</summary>
        public DateTimeOffset Add(DateTimeOffset now)
        {
            var free = _times.Count < RequestsPerMinute ? now : _times.Dequeue() + Minute;
            Last = free > now ? free : now;
            _times.Enqueue(Last);
            return Last;
        }
    }
}
