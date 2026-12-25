using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Scanner.Tests.Fakes;

internal static class TestFeed
{
    /// <summary>
    /// A <see cref="NuGetFeed"/> on <see cref="NuGetFeedJson.ServiceIndexUrl"/> whose every client sends
    /// through <paramref name="handler"/>, with no credential.
    /// </summary>
    public static NuGetFeed Over(HttpMessageHandler handler) =>
        new(
            new SingleClientHttpClientFactory(new HttpClient(handler)),
            NuGetFeedJson.ServiceIndexUrl,
            AuthCredential.None,
            NullLogger.Instance);

    /// <summary>A registration cache with nothing in it yet.</summary>
    public static NuGetRegistrationCache EmptyCache() => new(TimeProvider.System, NullLogger.Instance);
}
