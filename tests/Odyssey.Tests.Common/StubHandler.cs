namespace Odyssey.Tests.Common;

/// <summary>Answers each send from <paramref name="respond"/>. Records the last URL and the send count.</summary>
public sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    /// <summary>Answers every send with the same <paramref name="response"/>.</summary>
    public StubHandler(HttpResponseMessage response) : this(_ => response)
    {
    }

    public int SendCount { get; private set; }

    public string LastUrl { get; private set; } = string.Empty;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        SendCount++;
        LastUrl = request.RequestUri!.ToString();
        return Task.FromResult(respond(request));
    }
}
