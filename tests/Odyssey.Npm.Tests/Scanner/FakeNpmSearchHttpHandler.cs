using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Odyssey.Npm.Scanner.Tests;

internal sealed class FakeNpmSearchHttpHandler(string responseBody) : HttpMessageHandler
{
    public Uri? LastRequestUri { get; private set; }

    public AuthenticationHeaderValue? LastAuthorization { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        LastRequestUri = request.RequestUri;
        LastAuthorization = request.Headers.Authorization;
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
        };
        return Task.FromResult(response);
    }
}
