using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Tests.Scanning;

public sealed class ScanSourcesTests
{
    [Test]
    public async Task Descriptors_SourceWithAKeyHeader_ItsDetectorSendsTheKeyThere()
    {
        var source = new ScanSourceState
        {
            Id = Guid.NewGuid(),
            Type = ScanSourceType.NuGet,
            Ecosystem = "nuget",
            Url = "https://feed.corp/v3/index.json",
            Credential = new AuthCredential("s3cr3t", CredentialScheme.ApiKey, KeyHeader: "X-Api-Key"),
        };
        var target = new ScanTarget(Guid.NewGuid(), "Feed", "nuget", "Corp.Lib", null, [source]);
        using var request = new HttpRequestMessage();

        ScanSources.Descriptors(target).Single().ToDetectorDescriptor().Credential.ApplyTo(request);

        await Assert.That(request.Headers.GetValues("X-Api-Key").Single()).IsEqualTo("s3cr3t");
    }
}
