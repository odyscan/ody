namespace Odyssey.Tests.Common;

/// <summary>
/// An <see cref="IHttpClientFactory"/> that hands out the same <see cref="HttpClient"/> for every name,
/// so one fake handler drives a provider. It records the names asked for, because each named client
/// carries its own security policy.
/// </summary>
/// <remarks>A subject that disposes its clients needs a factory that hands out a new client per call.</remarks>
public sealed class SingleClientHttpClientFactory(HttpClient client) : IHttpClientFactory
{
    private readonly List<string> _requestedNames = [];

    public IReadOnlyList<string> RequestedNames => _requestedNames;

    /// <summary>The client name used for the request to <paramref name="url"/>, by request order.</summary>
    public string NameForRequestTo(IReadOnlyList<string> requestedUrls, string url)
    {
        var index = requestedUrls.ToList().IndexOf(url);
        return index >= 0 && index < _requestedNames.Count ? _requestedNames[index] : string.Empty;
    }

    public HttpClient CreateClient(string name)
    {
        _requestedNames.Add(name);
        return client;
    }
}
