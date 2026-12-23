using System.Net;

namespace Odyssey.Tests.Common;

/// <summary>
/// Serves a configured response per URL substring, so a subject runs without the network. Any other
/// URL gets 404. Like a real <see cref="HttpClient"/>, it throws on an already-cancelled token.
/// </summary>
public sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Dictionary<string, (HttpStatusCode Status, string Content, IReadOnlyDictionary<string, string>? Headers)> _responses = new();
    private readonly Dictionary<string, CancellationTokenSource> _cancelAfter = new();
    private readonly Dictionary<string, Exception> _failures = new();
    private readonly List<HttpRequestMessage> _sentRequests = [];
    private readonly Lock _sentRequestsLock = new();

    /// <summary>
    /// A copy of the requests handled so far. Subjects may send requests in parallel, so the live list
    /// could change while a test reads it.
    /// </summary>
    public IReadOnlyList<HttpRequestMessage> SentRequests
    {
        get { lock (_sentRequestsLock) return [.. _sentRequests]; }
    }

    public void AddResponse(
        string urlSubstring,
        HttpStatusCode status,
        string content,
        IReadOnlyDictionary<string, string>? headers = null) =>
        _responses[urlSubstring] = (status, content, headers);

    public void AddResponse(string urlSubstring, string content) =>
        AddResponse(urlSubstring, HttpStatusCode.OK, content);

    /// <summary>
    /// Cancels <paramref name="cts"/> once a request for <paramref name="urlSubstring"/> is served, so the
    /// <em>next</em> request of a multi-request walk sees a cancelled token.
    /// </summary>
    public void CancelAfter(string urlSubstring, CancellationTokenSource cts) =>
        _cancelAfter[urlSubstring] = cts;

    /// <summary>
    /// Throws <paramref name="exception"/> for a request matching <paramref name="urlSubstring"/>. A
    /// <see cref="TaskCanceledException"/> here mimics an <see cref="HttpClient"/> timeout, which a filter
    /// on the exception type alone mistakes for cancellation.
    /// </summary>
    public void ThrowFor(string urlSubstring, Exception exception) =>
        _failures[urlSubstring] = exception;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_sentRequestsLock)
            _sentRequests.Add(request);

        var url = WireUrl(request);

        foreach (var (key, cts) in _cancelAfter)
        {
            if (url.Contains(key, StringComparison.OrdinalIgnoreCase))
                cts.Cancel();
        }

        foreach (var (key, exception) in _failures)
        {
            if (url.Contains(key, StringComparison.OrdinalIgnoreCase))
                return Task.FromException<HttpResponseMessage>(exception);
        }

        foreach (var (key, (status, content, headers)) in _responses)
        {
            if (!url.Contains(key, StringComparison.OrdinalIgnoreCase))
                continue;

            var response = new HttpResponseMessage(status) { Content = new StringContent(content), RequestMessage = request };

            if (headers is not null)
            {
                foreach (var (name, value) in headers)
                    response.Headers.TryAddWithoutValidation(name, value);
            }

            return Task.FromResult(response);
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent(string.Empty)
        });
    }

    /// <summary>The URL as sent. <see cref="Uri.ToString"/> is not: it un-escapes non-ASCII escapes.</summary>
    private static string WireUrl(HttpRequestMessage request) => request.RequestUri?.AbsoluteUri ?? string.Empty;
}
