using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Security.NetworkTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning.Probers;
using RichardSzalay.MockHttp;

namespace Odyssey.Orchestration.Scanning.Tests.Probers;

internal static class EnrichmentSourceProberSetup
{
    internal const string GitHubProjectUrl = "https://github.com/owner/repo";

    internal static EnrichmentHint Hint(params UrlCandidate[] candidates) => new(candidates);
    internal static UrlCandidate Repo(string url) => new(url, UrlKind.Repository);
    internal static UrlCandidate Page(string url) => new(url, UrlKind.Homepage);

    internal static EnrichmentSourceProber CreateProber(
        MockHttpMessageHandler mockHttp,
        Func<string, CancellationToken, Task<bool>>? isPublicUrl = null,
        EnrichmentProberOptions? options = null,
        ILogger<EnrichmentSourceProber>? logger = null,
        Tenancy tenancy = Tenancy.MultiTenant,
        IPublicAddressGuard? guard = null,
        AmbientGitHubTokenReader? gitHubToken = null)
    {
        var redirectsLikeTheProberClient = new CredentialRedirectHandler(NullLogger<CredentialRedirectHandler>.Instance)
        {
            InnerHandler = mockHttp,
        };
        var factory = new SingleClientHttpClientFactory(new HttpClient(redirectsLikeTheProberClient));
        var opts = Options.Create(options ?? new EnrichmentProberOptions { TotalTimeoutMs = 5_000, PerProbeTimeoutMs = 4_000 });
        var proberLogger = logger ?? NullLogger<EnrichmentSourceProber>.Instance;

        guard ??= isPublicUrl is null
            ? new PublicAddressGuard(NullLogger<PublicAddressGuard>.Instance, TimeProvider.System)
            : new StubAddressGuard(isPublicUrl);

        return new EnrichmentSourceProber(factory, opts, proberLogger, guard, tenancy, gitHubToken);
    }

    /// <summary>A token reader that finds <paramref name="token"/>, or none when it is null, and never runs gh.</summary>
    internal static AmbientGitHubTokenReader GitHubToken(string? token) =>
        new(NullLogger.Instance, name => name == "GITHUB_TOKEN" ? token : null, _ => Task.FromResult<string?>(null));

    internal static MockHttpMessageHandler CaseSensitiveRepoWithFiles(params string[] filenames)
    {
        var mock = new MockHttpMessageHandler();
        foreach (var filename in filenames)
            mock.When(HttpMethod.Head, $"https://raw.githubusercontent.com/owner/repo/HEAD/{filename}").Respond(HttpStatusCode.OK);
        mock.Fallback.Respond(HttpStatusCode.NotFound);
        return mock;
    }

    internal const string FolderUrl = "https://github.com/owner/repo/tree/HEAD/packages/cli";

    internal static HttpResponseMessage Redirect(string location) =>
        new(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri(location) } };
}
