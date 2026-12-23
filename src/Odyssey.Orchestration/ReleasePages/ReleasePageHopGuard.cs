using System.Net;

namespace Odyssey.Orchestration.ReleasePages;

/// <summary>Refuses each redirect hop to an address that <see cref="ReleasePageLink.IsReadable"/> would not follow.</summary>
internal sealed class ReleasePageHopGuard : DelegatingHandler
{
    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        request.RequestUri is { } url && ReleasePageLink.IsReadable(url)
            ? base.SendAsync(request, cancellationToken)
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.MisdirectedRequest) { RequestMessage = request });
}
