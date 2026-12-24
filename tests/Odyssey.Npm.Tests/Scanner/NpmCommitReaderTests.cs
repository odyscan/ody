using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmCommitReaderTests
{
    [Test]
    [Arguments("""{"version":"1.0.0","gitHead":"abc123"}""", "abc123")]
    [Arguments("""{"version":"1.0.0"}""", null)]
    [Arguments("""{"version":"1.0.0","gitHead":{"sha":"abc123"}}""", null)]
    public async Task ReadCommitAsync_ReadsTheVersionsGitHead(string document, string? expected)
    {
        var handler = new FakeNpmHttpHandler().AddResponse("zod/1.0.0", document);

        await Assert.That(await ReadAsync(handler)).IsEqualTo(expected);
    }

    [Test]
    public async Task ReadCommitAsync_VersionNotOnTheRegistry_GivesNone()
    {
        var handler = new FakeNpmHttpHandler().AddErrorResponse("zod/1.0.0", HttpStatusCode.NotFound);

        await Assert.That(await ReadAsync(handler)).IsNull();
    }

    private static Task<string?> ReadAsync(FakeNpmHttpHandler handler)
    {
        var registry = new NpmRegistryClient(
            new HttpClient(handler), NullLogger<NpmRegistryClient>.Instance, Options.Create(new NpmScannerOptions()));
        return new NpmCommitReader(registry).ReadCommitAsync(
            new SourceDescriptor(ScanSourceType.Npm, NpmEcosystem.DefaultRegistryUrl, AuthCredential.None, "zod"),
            "1.0.0",
            CancellationToken.None);
    }
}
