using System.Net;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Probers;

/// <summary>Sends a rate-limited host nothing more until its wait passes: asking early earns a stricter limit.</summary>
internal sealed class RateLimitedHostHandler(RateLimitedHosts hosts) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var host = request.RequestUri!.IdnHost;
        if (hosts.IsLimited(host))
        {
            throw new HostRateLimitedException(host);
        }

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.TooManyRequests)
        {
            return response;
        }

        hosts.Limit(host, response);
        response.Dispose();
        throw new HostRateLimitedException(host);
    }
}
