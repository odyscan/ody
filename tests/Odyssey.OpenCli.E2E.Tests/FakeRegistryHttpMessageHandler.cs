using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Odyssey.OpenCli.E2E.Tests;

/// <summary>
/// Serves canned npm, NuGet, OSV and jsDelivr payloads to every HttpClient the CLI builds, so the real engine clients
/// run without network. Anything unexpected is recorded and answered 404. Full and abbreviated packument
/// requests share one document, since the parser reads the same keys from either.
/// </summary>
internal sealed class FakeRegistryHttpMessageHandler(HermeticRegistries registries) : HttpMessageHandler
{
    private readonly ConcurrentQueue<string> _unexpectedRequests = [];
    private readonly ConcurrentQueue<string> _requests = [];

    /// <summary>Every request served, as "host + path", in arrival order, though the scan sends in parallel.</summary>
    public IReadOnlyList<string> Requests => [.. _requests];

    public IReadOnlyList<string> UnexpectedRequests => [.. _unexpectedRequests];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var requestUri = request.RequestUri ?? throw new InvalidOperationException("Request has no URI.");

        _requests.Enqueue($"{requestUri.Host}{requestUri.AbsolutePath}");

        if (requestUri.Host == "registry.npmjs.org")
        {
            var package = requestUri.AbsolutePath.Trim('/');
            var (id, version) = package.Split('/') is { Length: 2 } parts
                ? (parts[0], parts[1])
                : (package, null);

            if (id == "lodash")
            {
                if (version is null)
                    return Task.FromResult(Json(registries.BuildLodashPackument()));

                return registries.LodashVersions.Any(v => v.Version == version)
                    ? Task.FromResult(Json(registries.BuildLodashVersionDocument(version)))
                    : Task.FromResult(UnknownVersion(request));
            }
        }

        if (requestUri.Host == "api.nuget.org")
        {
            var path = requestUri.AbsolutePath;
            if (path == "/v3/index.json")
                return Task.FromResult(Json(HermeticRegistries.NuGetServiceIndexJson));

            if (path == $"{HermeticRegistries.NuGetRegistrationsPath}serilog/index.json")
                return Task.FromResult(Json(registries.BuildSerilogRegistration()));

            var isReleaseNotesLeaf = path.StartsWith($"{HermeticRegistries.NuGetRegistrationsPath}serilog/", StringComparison.Ordinal);
            if (isReleaseNotesLeaf)
                return Task.FromResult(Json("{}"));
        }

        if (requestUri.Host == "data.jsdelivr.com")
        {
            return Task.FromResult(Json("""{"files":[{"name":"/package.json"}]}"""));
        }

        if (requestUri.Host == "api.osv.dev")
        {
            return Task.FromResult(Json("""{"results":[]}"""));
        }

        _unexpectedRequests.Enqueue($"{request.Method} {requestUri}");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            RequestMessage = request,
        });
    }

    /// <summary>Answers 404, as the real registry does for a version it does not have.</summary>
    private static HttpResponseMessage UnknownVersion(HttpRequestMessage request) =>
        new(HttpStatusCode.NotFound) { RequestMessage = request };

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
}
