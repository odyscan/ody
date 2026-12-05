using System.Net;
using System.Text;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Tests.Common;

/// <summary>
/// An <see cref="HttpMessageHandler"/> fake that checks credentials: <c>401</c> when the expected one is
/// missing or wrong, otherwise the JSON registered for the URL, or 404.
/// </summary>
public sealed class FakeAuthenticatedHttpHandler(AuthCredential expectedCredential) : HttpMessageHandler
{
    private readonly List<(string UrlSubstring, string JsonBody)> _responses = [];

    public FakeAuthenticatedHttpHandler AddResponse(string urlSubstring, string jsonBody)
    {
        _responses.Add((urlSubstring, jsonBody));
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (!ValidateAuth(request))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var url = request.RequestUri?.ToString() ?? string.Empty;
        foreach (var (pattern, body) in _responses)
        {
            if (url.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                });
            }
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private bool ValidateAuth(HttpRequestMessage request)
    {
        if (expectedCredential.Token is null || expectedCredential.Scheme == CredentialScheme.None)
            return true;

        return expectedCredential.Scheme switch
        {
            CredentialScheme.BasicPassword => ValidateBasicAuth(request),
            CredentialScheme.BearerToken => ValidateBearerAuth(request),
            CredentialScheme.ApiKey => ValidateApiKey(request),
            _ => false
        };
    }

    private bool ValidateBasicAuth(HttpRequestMessage request)
    {
        if (request.Headers.Authorization?.Scheme != "Basic") return false;
        var expected = Convert.ToBase64String(Encoding.UTF8.GetBytes(":" + expectedCredential.Token));
        return request.Headers.Authorization.Parameter == expected;
    }

    private bool ValidateBearerAuth(HttpRequestMessage request) =>
        request.Headers.Authorization?.Scheme == "Bearer" &&
        request.Headers.Authorization.Parameter == expectedCredential.Token;

    private bool ValidateApiKey(HttpRequestMessage request) =>
        request.Headers.TryGetValues(
            expectedCredential.KeyHeader ?? AuthCredential.DefaultApiKeyHeaderName, out var values) &&
        values.Contains(expectedCredential.Token, StringComparer.Ordinal);
}
