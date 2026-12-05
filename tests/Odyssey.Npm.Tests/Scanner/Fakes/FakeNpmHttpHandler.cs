using System.Net;
using System.Net.Http.Headers;
using Odyssey.Abstractions.Security;
using System.Text;

namespace Odyssey.Npm.Scanner.Tests.Fakes;

/// <summary>
/// Answers with canned JSON keyed by URL substring and, optionally, <c>Accept</c> header, and logs each
/// request.
/// </summary>
internal sealed class FakeNpmHttpHandler : HttpMessageHandler
{
    private readonly List<(string UrlSubstring, string? AcceptContains, HttpStatusCode StatusCode, string Body)> _responses = [];
    private readonly Dictionary<string, Func<string, HttpResponseMessage>> _fullPackuments = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string UrlSubstring, Action Fail)> _failures = [];

    public List<(string Url, AuthenticationHeaderValue? Authorization, string? Accept)> RequestLog { get; } = [];

    /// <summary>Each request's own response cap, in <see cref="RequestLog"/> order.</summary>
    public List<int?> MaxResponseBytesLog { get; } = [];

    public FakeNpmHttpHandler AddResponse(string urlSubstring, string jsonBody, string? acceptContains = null)
    {
        _responses.Add((urlSubstring, acceptContains, HttpStatusCode.OK, jsonBody));
        return this;
    }

    /// <summary>
    /// Matches only the full packument request, which a URL substring cannot tell from the version documents.
    /// </summary>
    public FakeNpmHttpHandler AddFullPackument(string packageId, string jsonBody)
    {
        _fullPackuments[PathSegmentOf(packageId)] = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
        };
        return this;
    }

    /// <summary>Refuses <paramref name="packageId"/>'s full packument as over its byte cap.</summary>
    public FakeNpmHttpHandler RefuseFullPackument(string packageId)
    {
        _fullPackuments[PathSegmentOf(packageId)] = url => throw new ResponseTooLargeException(url, maxBytes: 1, observedBytes: 2);
        return this;
    }

    /// <summary>Answers <paramref name="packageId"/>'s full packument with <paramref name="statusCode"/>.</summary>
    public FakeNpmHttpHandler FailFullPackument(string packageId, HttpStatusCode statusCode)
    {
        _fullPackuments[PathSegmentOf(packageId)] = url => new HttpResponseMessage(statusCode)
        {
            Content = new StringContent($"Simulated {(int)statusCode} for: {url}")
        };
        return this;
    }

    /// <summary>
    /// Cancels <paramref name="caller"/> while <paramref name="packageId"/>'s full packument is in flight.
    /// </summary>
    public FakeNpmHttpHandler CancelDuringFullPackument(string packageId, CancellationTokenSource caller)
    {
        _fullPackuments[PathSegmentOf(packageId)] = _ =>
        {
            caller.Cancel();
            throw new OperationCanceledException(caller.Token);
        };
        return this;
    }

    private static string PathSegmentOf(string packageId) =>
        packageId.TryToNpmRegistryPathSegment(out var segment) ? segment : packageId;

    /// <summary>Times out every request whose URL contains <paramref name="urlSubstring"/>.</summary>
    public FakeNpmHttpHandler TimeOut(string urlSubstring)
    {
        _failures.Add((urlSubstring, () => throw new TaskCanceledException("Simulated timeout.")));
        return this;
    }

    /// <summary>
    /// Cancels <paramref name="caller"/> while a request whose URL contains <paramref name="urlSubstring"/>
    /// is in flight.
    /// </summary>
    public FakeNpmHttpHandler CancelDuring(string urlSubstring, CancellationTokenSource caller)
    {
        _failures.Add((urlSubstring, () =>
        {
            caller.Cancel();
            throw new OperationCanceledException(caller.Token);
        }
        ));
        return this;
    }

    public FakeNpmHttpHandler AddErrorResponse(string urlSubstring, HttpStatusCode statusCode)
    {
        _responses.Add((urlSubstring, null, statusCode, string.Empty));
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var url = request.RequestUri?.AbsoluteUri ?? string.Empty;
        var authHeader = request.Headers.Authorization;
        var accept = request.Headers.Accept.ToString();

        RequestLog.Add((url, authHeader, accept));
        MaxResponseBytesLog.Add(request.MaxResponseBytes());

        foreach (var (pattern, fail) in _failures)
        {
            if (url.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                fail();
        }

        if (!accept.Contains(NpmRegistryClient.AbbreviatedAcceptHeader, StringComparison.OrdinalIgnoreCase)
            && _fullPackuments.TryGetValue(url[(url.LastIndexOf('/') + 1)..], out var respond))
        {
            return Task.FromResult(respond(url));
        }

        foreach (var (pattern, acceptPattern, status, body) in _responses)
        {
            if (!url.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                continue;

            if (acceptPattern is not null &&
                !accept.Contains(acceptPattern, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (status == HttpStatusCode.OK)
            {
                return Task.FromResult(new HttpResponseMessage(status)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent($"Simulated {(int)status} for: {url}")
            });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent($"No fake response registered for URL: {url}")
        });
    }
}
