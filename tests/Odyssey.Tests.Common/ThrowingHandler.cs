namespace Odyssey.Tests.Common;

/// <summary>Fails every send with a freshly built exception, counting the attempts.</summary>
public sealed class ThrowingHandler(Func<Exception> exception) : HttpMessageHandler
{
    public ThrowingHandler(Exception exception) : this(() => exception)
    {
    }

    public int SendCount { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        SendCount++;
        return Task.FromException<HttpResponseMessage>(exception());
    }
}
