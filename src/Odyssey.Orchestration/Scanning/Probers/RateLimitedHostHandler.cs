using System.Net;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Enrichers;

namespace Odyssey.Orchestration.Scanning.Probers;

/// <summary>Sends a rate-limited host nothing more until its wait passes: asking early earns a stricter limit.</summary>
internal sealed class RateLimitedHostHandler(RateLimitedHosts hosts) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var host = request.RequestUri!.IdnHost;
        if (hosts.IsLimited(request))
        {
            throw new HostRateLimitedException(host);
        }

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!IsRateLimit(host, response))
        {
            return response;
        }

        hosts.Limit(request, response);
        response.Dispose();
        throw new HostRateLimitedException(host);
    }

    /// <summary>
    /// Only GitHub's 403 can mean a rate limit. Another site's, such as a homepage behind a bot blocker, is its
    /// answer, and must not fail the lookup of the package's other sources.
    /// </summary>
    private static bool IsRateLimit(string host, HttpResponseMessage response) =>
        host is "api.github.com" or "github.com" or "raw.githubusercontent.com"
            ? response.IsRateLimited()
            : response.StatusCode == HttpStatusCode.TooManyRequests;
}
