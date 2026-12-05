namespace Odyssey.Orchestration.Enrichers.Tests.Fakes;

internal sealed class ThrowingHttpMessageHandler(Func<Exception> exceptionFactory) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        throw exceptionFactory();
    }
}
