using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Odyssey.Abstractions.Security;

namespace Odyssey.NuGet.Scanner.Tests.Fakes;

/// <summary>
/// Answers each request with the first registered response whose substring its URL contains, and logs the
/// request headers.
/// </summary>
internal sealed class FakeCatalogHttpHandler : HttpMessageHandler
{
    private readonly List<(string UrlSubstring, Func<HttpResponseMessage> Respond)> _responders = [];
    private readonly Lock _requestLogLock = new();

    /// <remarks>
    /// Writes are synchronized, so a client may send requests concurrently. Read the log only after the call
    /// under test has completed.
    /// </remarks>
    public List<(string Url, AuthenticationHeaderValue? Authorization, string? ApiKey)> RequestLog { get; } = [];

    /// <summary>The response cap each request carried, by URL.</summary>
    public Dictionary<string, int?> MaxResponseBytesByUrl { get; } = [];

    public FakeCatalogHttpHandler AddResponse(string urlSubstring, string jsonBody) =>
        AddResponse(urlSubstring, jsonBody, "application/json");

    public FakeCatalogHttpHandler AddResponse(string urlSubstring, string body, string mediaType) =>
        Respond(urlSubstring, () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, mediaType),
        });

    /// <summary>Throws as a transport failure would, such as a refused connection.</summary>
    public FakeCatalogHttpHandler ThrowFor(string urlSubstring, Exception exception) =>
        Respond(urlSubstring, () => throw exception);

    /// <summary>Answers with a status and no body.</summary>
    public FakeCatalogHttpHandler AddStatus(string urlSubstring, HttpStatusCode status) =>
        Respond(urlSubstring, () => new HttpResponseMessage(status));

    public FakeCatalogHttpHandler AddRedirect(string urlSubstring, string location) =>
        Respond(urlSubstring, () => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri(location) } });

    private FakeCatalogHttpHandler Respond(string urlSubstring, Func<HttpResponseMessage> respond)
    {
        _responders.Add((urlSubstring, respond));
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var url = request.RequestUri?.AbsoluteUri ?? string.Empty;

        lock (_requestLogLock)
        {
            MaxResponseBytesByUrl[url] = request.MaxResponseBytes();
        }

        string? apiKey = request.Headers.TryGetValues("X-NuGet-ApiKey", out var vals)
            ? vals.FirstOrDefault()
            : null;

        lock (_requestLogLock)
            RequestLog.Add((url, request.Headers.Authorization, apiKey));

        var respond = _responders.FirstOrDefault(r => url.Contains(r.UrlSubstring, StringComparison.OrdinalIgnoreCase)).Respond;
        if (respond is null)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent($"No fake response registered for URL: {url}")
            });
        }

        try
        {
            return Task.FromResult(respond());
        }
        catch (Exception ex)
        {
            return Task.FromException<HttpResponseMessage>(ex);
        }
    }
}
