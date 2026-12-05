using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmRegistryClientResponseCapTests
{
    private const string Registry = NpmEcosystem.DefaultRegistryUrl;

    [Test]
    public async Task GetFullPackument_TakesTheClientCeilingWithoutTighteningIt()
    {
        var handler = new FakeNpmHttpHandler().AddResponse("/lodash", """{"name":"lodash"}""");

        await CreateClient(handler).GetFullPackumentAsync(
            Registry, "lodash", AuthCredentialForTest, CancellationToken.None);

        await Assert.That(handler.MaxResponseBytesLog[0]).IsNull().Because("the client's own cap is sized for the full packument, so the request sets none");
    }

    [Test]
    public async Task GetAbbreviatedPackument_TakesTheClientCeilingWithoutTighteningIt()
    {
        var handler = new FakeNpmHttpHandler().AddResponse("/lodash", """{"name":"lodash"}""");

        await CreateClient(handler).GetAbbreviatedPackumentAsync(
            Registry, "lodash", AuthCredentialForTest, CancellationToken.None);

        await Assert.That(handler.MaxResponseBytesLog[0]).IsNull().Because("busy packages' abbreviated packuments outgrew a tighter cap (@typescript-eslint/parser 8.5 MB, next 25.7 MB)");
    }

    [Test]
    public async Task GetVersionMetadata_CarriesTheTightestCap()
    {
        var handler = new FakeNpmHttpHandler().AddResponse("/lodash/4.17.21", """{"name":"lodash"}""");

        await CreateClient(handler).GetVersionMetadataAsync(
            Registry, "lodash", "4.17.21", AuthCredentialForTest, CancellationToken.None);

        await Assert.That(handler.MaxResponseBytesLog[0])
            .IsEqualTo(NpmRegistryClient.MaxVersionDocumentBytes).Because("the smallest read must not inherit the largest cap");
        await Assert.That(NpmRegistryClient.MaxVersionDocumentBytes)
            .IsLessThan(NpmRegistryClient.MaxPackumentBytes);
    }

    private static AuthCredential AuthCredentialForTest => AuthCredential.None;

    private static NpmRegistryClient CreateClient(FakeNpmHttpHandler handler) =>
        new(new HttpClient(handler),
            NullLogger<NpmRegistryClient>.Instance,
            Options.Create(new NpmScannerOptions()));
}
