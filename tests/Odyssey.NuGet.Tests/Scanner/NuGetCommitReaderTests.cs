using System.Xml;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed class NuGetCommitReaderTests
{
    private const string Feed = "https://feed.example/v3/index.json";
    private const string NuspecUrl = "https://feed.example/packages/test.pkg/1.0.0-beta/test.pkg.nuspec";

    private const string IndexWithPackages =
        """{"version":"3.0.0","resources":[{"@id":"https://feed.example/packages/","@type":"PackageBaseAddress/3.0.0"}]}""";

    private readonly FakeHttpMessageHandler _http = new();

    [Test]
    [Arguments("""<repository type="git" url="https://github.com/o/r" commit="abc123" />""", "abc123")]
    [Arguments("""<repository type="git" url="https://github.com/o/r" />""", null)]
    [Arguments("", null)]
    public async Task ReadCommitAsync_ReadsTheNuspecsRepository(string repository, string? expected)
    {
        _http.AddResponse(Feed, IndexWithPackages);
        _http.AddResponse(NuspecUrl, Nuspec(repository));

        await Assert.That(await ReadAsync()).IsEqualTo(expected);
    }

    [Test]
    [Arguments(IndexWithPackages)]
    [Arguments("""{"version":"3.0.0","resources":[]}""")]
    public async Task ReadCommitAsync_NoNuspecServed_GivesNone(string index)
    {
        _http.AddResponse(Feed, index);

        await Assert.That(await ReadAsync()).IsNull();
    }

    [Test]
    public async Task ReadCommitAsync_NuspecWithADtd_IsRefused()
    {
        _http.AddResponse(Feed, IndexWithPackages);
        _http.AddResponse(NuspecUrl, """<!DOCTYPE p [<!ENTITY e SYSTEM "file:///etc/passwd">]><package>&e;</package>""");

        await Assert.That(ReadAsync).Throws<XmlException>();
    }

    private static string Nuspec(string repository) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>Test.Pkg</id>{repository}</metadata></package>
        """;

    private Task<string?> ReadAsync()
    {
        var clients = new SingleClientHttpClientFactory(new HttpClient(_http));
        var reader = new NuGetCommitReader(
            clients, new NuGetServiceIndex(clients, TimeProvider.System, NullLogger<NuGetServiceIndex>.Instance), NullLogger<NuGetCommitReader>.Instance);
        return reader.ReadCommitAsync(
            new SourceDescriptor(ScanSourceType.NuGet, Feed, AuthCredential.None, "Test.Pkg"), "1.0.0-Beta", CancellationToken.None);
    }
}
