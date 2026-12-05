using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmRegistryClientAuthTests
{
    private const string Registry = NpmEcosystem.DefaultRegistryUrl;
    private const string PackumentJson = """{"name":"lodash","dist-tags":{"latest":"4.17.21"}}""";

    private static NpmRegistryClient CreateClient(HttpMessageHandler handler) =>
        new(new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, Options.Create(new NpmScannerOptions()));

    [Test]
    public async Task GetFullPackumentAsync_WithCorrectBearerToken_ReturnsPackument()
    {
        var credential = new AuthCredential("secret-token", CredentialScheme.BearerToken);
        var handler = new FakeAuthenticatedHttpHandler(credential)
            .AddResponse("private-pkg", PackumentJson);
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "private-pkg", credential, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Name).IsEqualTo("lodash");
    }

    [Test]
    public async Task GetFullPackumentAsync_WithWrongBearerToken_ThrowsHttpRequestException()
    {
        var expectedCredential = new AuthCredential("correct-token", CredentialScheme.BearerToken);
        var wrongCredential = new AuthCredential("wrong-token", CredentialScheme.BearerToken);
        var handler = new FakeAuthenticatedHttpHandler(expectedCredential)
            .AddResponse("private-pkg", PackumentJson);
        var client = CreateClient(handler);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetFullPackumentAsync(Registry, "private-pkg", wrongCredential, CancellationToken.None));
    }

    [Test]
    public async Task GetFullPackumentAsync_WithCorrectBasicPassword_ReturnsPackument()
    {
        var credential = new AuthCredential("mypassword", CredentialScheme.BasicPassword);
        var handler = new FakeAuthenticatedHttpHandler(credential)
            .AddResponse("private-pkg", PackumentJson);
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "private-pkg", credential, CancellationToken.None);

        await Assert.That(result).IsNotNull();
    }

    [Test]
    public async Task GetFullPackumentAsync_WithNoCredentialOnPublicRegistry_ReturnsPackument()
    {
        var handler = new FakeAuthenticatedHttpHandler(AuthCredential.None)
            .AddResponse("lodash", PackumentJson);
        var client = CreateClient(handler);

        var result = await client.GetFullPackumentAsync(Registry, "lodash", AuthCredential.None, CancellationToken.None);

        await Assert.That(result).IsNotNull();
    }
}
