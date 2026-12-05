using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Advisories.Tests;

internal static class OsvAdvisoryClientSetup
{
    internal static OsvAdvisoryClient CreateClient(
        FakeHttpMessageHandler handler, IAdvisoryDetailCache? detailCache = null) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://api.osv.dev/") },
            NullLogger<OsvAdvisoryClient>.Instance,
            detailCache);

    internal static readonly OsvAdvisoryQuery Lodash = new("npm", "lodash", "4.17.20");
    internal static readonly OsvAdvisoryQuery Express = new("npm", "express", "4.18.0");

    internal const string FlaggedId = "GHSA-1234-5678-90ab";

    /// <summary>A client whose single flagged advisory hydrates to <paramref name="detailJson"/>.</summary>
    internal static OsvAdvisoryClient CreateClientReturningDetail(string detailJson)
    {
        var handler = new FakeHttpMessageHandler();
        handler.AddResponse("v1/querybatch", $$"""{"results":[{"vulns":[{"id":"{{FlaggedId}}"}]}]}""");
        handler.AddResponse($"v1/vulns/{FlaggedId}", detailJson);
        return CreateClient(handler);
    }
}
