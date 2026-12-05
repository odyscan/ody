using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmRegistryClientTests
{
    private const string Registry = NpmEcosystem.DefaultRegistryUrl;

    private static NpmRegistryClient CreateClient(FakeNpmHttpHandler handler) =>
        new(new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, Options.Create(new NpmScannerOptions()));

    [Test]
    public async Task TryForPackage_ScopedPackage_CorrectUrl()
    {
        NpmRegistryUrl.TryForPackage(Registry, "@angular/core", out var url);

        await Assert.That(url).IsEqualTo("https://registry.npmjs.org/@angular%2Fcore");
    }

    [Test]
    public async Task TryForPackage_TrimsTrailingSlash()
    {
        NpmRegistryUrl.TryForPackage("https://registry.npmjs.org/", "lodash", out var url);

        await Assert.That(url).IsEqualTo("https://registry.npmjs.org/lodash");
    }

    [Test]
    [Arguments(".")]
    [Arguments("..")]
    public async Task TryForPackage_RelativeSegmentIdentifier_FailsClosed(string packageId)
    {
        var built = NpmRegistryUrl.TryForPackage(Registry, packageId, out var url);

        await Assert.That(built).IsFalse().Because("a crafted id skips one package instead of failing the run");
        await Assert.That(url).IsEmpty();
    }

    [Test]
    public async Task GetFullPackumentAsync_WithValidResponse_ReturnsPackument()
    {
        const string json = """{"name":"lodash","dist-tags":{"latest":"4.17.21"}}""";
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Name).IsEqualTo("lodash");
    }

    [Test]
    public async Task GetFullPackumentAsync_OnNotFound_ReturnsNull()
    {
        var handler = new FakeNpmHttpHandler().AddErrorResponse("nonexistent-pkg", HttpStatusCode.NotFound);
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "nonexistent-pkg", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task GetFullPackumentAsync_DoesNotSendAbbreviatedAcceptHeader()
    {
        const string json = """{"name":"lodash"}""";
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var client = CreateClient(handler);

        await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        var log = handler.RequestLog.Single();
        await Assert.That(log.Accept ?? string.Empty)
            .DoesNotContain(NpmRegistryClient.AbbreviatedAcceptHeader);
    }

    [Test]
    public async Task GetAbbreviatedPackumentAsync_SendsCorrectAcceptHeader()
    {
        const string json = """{"name":"lodash","dist-tags":{"latest":"4.17.21"},"time":{}}""";
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", json, NpmRegistryClient.AbbreviatedAcceptHeader);
        var client = CreateClient(handler);

        var result = await client.GetAbbreviatedPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        var log = handler.RequestLog.Single();
        await Assert.That(log.Accept).Contains(NpmRegistryClient.AbbreviatedAcceptHeader);
    }

    [Test]
    [Arguments("\"name\":5")]
    [Arguments("\"dist-tags\":{\"latest\":\"1.0.0\",\"beta\":1}")]
    [Arguments("\"dist-tags\":[\"1.0.0\"]")]
    public async Task GetAbbreviatedPackumentAsync_TopLevelFieldInAnOddShape_StillReadsTheVersions(string field)
    {
        var json = "{" + field + ",\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", json, NpmRegistryClient.AbbreviatedAcceptHeader);

        var result = await CreateClient(handler).GetAbbreviatedPackumentAsync(
            Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Versions!.Keys).IsEquivalentTo(["1.0.0"]);
    }

    [Test]
    public async Task GetAbbreviatedPackumentAsync_OnNotFound_ReturnsNull()
    {
        var handler = new FakeNpmHttpHandler().AddErrorResponse("missing-pkg", HttpStatusCode.NotFound);
        var client = CreateClient(handler);

        var result = await client.GetAbbreviatedPackumentAsync(Registry, "missing-pkg", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task GetVersionMetadataAsync_BuildsCorrectUrl()
    {
        const string json = """{"name":"lodash","version":"4.17.21"}""";
        var handler = new FakeNpmHttpHandler().AddResponse("lodash/4.17.21", json);
        var client = CreateClient(handler);

        var result = await client.GetVersionMetadataAsync(Registry, "lodash", "4.17.21", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Version).IsEqualTo("4.17.21");
        await Assert.That(handler.RequestLog[0].Url).Contains("lodash/4.17.21");
    }

    [Test]
    public async Task GetVersionMetadataAsync_OnNotFound_ReturnsNull()
    {
        var handler = new FakeNpmHttpHandler().AddErrorResponse("lodash/99.0.0", HttpStatusCode.NotFound);
        var client = CreateClient(handler);

        var result = await client.GetVersionMetadataAsync(Registry, "lodash", "99.0.0", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task GetFullPackumentAsync_WithBearerToken_SendsBearerAuthHeader()
    {
        const string json = """{"name":"private-pkg"}""";
        var handler = new FakeNpmHttpHandler().AddResponse("private-pkg", json);
        var client = CreateClient(handler);
        var credential = new AuthCredential("my-token", CredentialScheme.BearerToken);

        await client.GetFullPackumentAsync(Registry, "private-pkg", credential, CancellationToken.None);

        var auth = handler.RequestLog[0].Authorization;
        await Assert.That(auth).IsNotNull();
        await Assert.That(auth!.Scheme).IsEqualTo("Bearer");
        await Assert.That(auth.Parameter).IsEqualTo("my-token");
    }

    [Test]
    public async Task GetFullPackumentAsync_WithBasicPassword_SendsBasicAuthHeader()
    {
        const string json = """{"name":"private-pkg"}""";
        var handler = new FakeNpmHttpHandler().AddResponse("private-pkg", json);
        var client = CreateClient(handler);
        var credential = new AuthCredential("secret", CredentialScheme.BasicPassword);

        await client.GetFullPackumentAsync(Registry, "private-pkg", credential, CancellationToken.None);

        var auth = handler.RequestLog[0].Authorization;
        await Assert.That(auth).IsNotNull();
        await Assert.That(auth!.Scheme).IsEqualTo("Basic");
    }

    [Test]
    public async Task GetFullPackumentAsync_WithNoCredential_SendsNoAuthHeader()
    {
        const string json = """{"name":"lodash"}""";
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var client = CreateClient(handler);

        await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.RequestLog[0].Authorization).IsNull();
    }

    [Test]
    public async Task GetFullPackumentAsync_ScopedPackage_EncodesUrlCorrectly()
    {
        const string json = """{"name":"@angular/core"}""";
        var handler = new FakeNpmHttpHandler().AddResponse("@angular%2Fcore", json);
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "@angular/core", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(handler.RequestLog[0].Url).Contains("@angular%2Fcore");
        await Assert.That(handler.RequestLog[0].Url).DoesNotContain("%40");
    }

    [Test]
    public async Task GetFullPackumentAsync_TraversalPackageName_RequestStaysUnderRegistryPath()
    {
        var handler = new FakeNpmHttpHandler();
        var client = CreateClient(handler);

        await client.GetFullPackumentAsync(
            Registry, "../../etc/passwd", AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.RequestLog[0].Url)
            .IsEqualTo("https://registry.npmjs.org/..%2F..%2Fetc%2Fpasswd");
    }

    [Test]
    public async Task GetFullPackumentAsync_PackageNameWithQueryDelimiter_EncodesItIntoThePath()
    {
        var handler = new FakeNpmHttpHandler();
        var client = CreateClient(handler);

        await client.GetFullPackumentAsync(
            Registry, "lodash?malicious=1", AuthCredential.None, CancellationToken.None);

        await Assert.That(handler.RequestLog[0].Url)
            .IsEqualTo("https://registry.npmjs.org/lodash%3Fmalicious%3D1");
    }
}
