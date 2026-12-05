using System.Net;

namespace Odyssey.Tests.Common;

/// <summary>Answers every send with <paramref name="status"/> and counts the sends. Thread-safe.</summary>
public sealed class CountingHandler(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
{
    private int _sendCount;

    public int SendCount => Volatile.Read(ref _sendCount);

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _sendCount);
        return Task.FromResult(new HttpResponseMessage(status));
    }
}
