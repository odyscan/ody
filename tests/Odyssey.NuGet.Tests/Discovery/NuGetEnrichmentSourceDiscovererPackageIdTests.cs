using Odyssey.Abstractions.Security.CredentialTrust;
using static Odyssey.NuGet.Discovery.Tests.NuGetEnrichmentSourceDiscovererSetup;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetEnrichmentSourceDiscovererPackageIdTests
{
    private const string GitHubUrl = "https://github.com/owner/repo";

    [Test]
    public async Task DiscoverAsync_PackageIdLowercasedInRegistrationUrl()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));
        handler.AddResponse("fluentvalidation", RegistrationIndexWithProjectUrl(GitHubUrl));

        var result = await discoverer.DiscoverAsync("FluentValidation", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        var request = handler.SentRequests.Last();
        await Assert.That(request.RequestUri!.ToString()).Contains("fluentvalidation");
    }

    [Test]
    public async Task DiscoverAsync_TraversalPackageId_RequestStaysUnderRegistrationPath()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));

        await discoverer.DiscoverAsync("../../etc/passwd", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.SentRequests.Last().RequestUri!.AbsoluteUri).IsEqualTo(
            "https://api.nuget.org/v3/registration5/..%2F..%2Fetc%2Fpasswd/index.json");
    }

    [Test]
    [Arguments("pkg?x=1", "https://api.nuget.org/v3/registration5/pkg%3Fx%3D1/index.json")]
    [Arguments("pkg#frag", "https://api.nuget.org/v3/registration5/pkg%23frag/index.json")]
    public async Task DiscoverAsync_PackageIdWithUrlDelimiter_KeepsItInThePathSegment(
        string packageId, string expectedUrl)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));

        await discoverer.DiscoverAsync(packageId, FeedUrl, AuthCredential.None, CancellationToken.None);

        var requested = handler.SentRequests.Last().RequestUri!;

        await Assert.That(requested.AbsoluteUri).IsEqualTo(expectedUrl);
        await Assert.That(requested.Query).IsEmpty();
        await Assert.That(requested.Fragment).IsEmpty();
    }

    [Test]
    public async Task DiscoverAsync_DottedPackageId_IsLowercasedButNotEscaped()
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));

        await discoverer.DiscoverAsync("Microsoft.Extensions.Logging", FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.SentRequests.Last().RequestUri!.AbsoluteUri).IsEqualTo(
            "https://api.nuget.org/v3/registration5/microsoft.extensions.logging/index.json").Because("\".\" is unreserved in a URL, so it stays as is");
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task DiscoverAsync_RelativeSegmentPackageId_SendsNoRegistrationRequest(string packageId)
    {
        var (discoverer, handler) = Create();
        handler.AddResponse(FeedUrl, ServiceIndexJson(RegistrationBaseUrl));

        var result = await discoverer.DiscoverAsync(packageId, FeedUrl, AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(handler.SentRequests).IsEmpty().Because("\".\" and \"..\" cannot be made safe by encoding; the request count is checked, since \"..\" collapses to a URL the fake answers like the service index");
    }
}
