namespace Odyssey.Tests.Common;

/// <summary>Walks an <see cref="HttpMessageHandler"/> chain built by <c>IHttpClientFactory</c>.</summary>
public static class HttpMessageHandlerChain
{
    /// <summary>
    /// The handler at the end of the chain. Every client is built on a <see cref="SocketsHttpHandler"/>,
    /// whose <see cref="SocketsHttpHandler.ConnectCallback"/> screens each connection's address.
    /// </summary>
    public static SocketsHttpHandler ResolvePrimaryHandler(HttpMessageHandler handler) =>
        (SocketsHttpHandler)ResolvePrimary(handler);

    public static HttpMessageHandler ResolvePrimary(HttpMessageHandler handler)
    {
        while (handler is DelegatingHandler delegating)
            handler = delegating.InnerHandler!;

        return handler;
    }

    public static bool Contains<T>(HttpMessageHandler handler)
        where T : DelegatingHandler => Find<T>(handler) is not null;

    public static T? Find<T>(HttpMessageHandler handler)
        where T : DelegatingHandler
    {
        while (handler is DelegatingHandler delegating)
        {
            if (delegating is T match)
                return match;

            handler = delegating.InnerHandler!;
        }

        return null;
    }
}
