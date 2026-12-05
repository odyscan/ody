using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Tests;

/// <summary>
/// The last hop before a request is built. A field this mapper drops is stored and shown as set, but never sent.
/// </summary>
public sealed class ConfiguredSourceExtensionsTests
{
    private static ConfiguredSource Basic(string username) =>
        new(ScanSourceType.NuGet, "https://nexus.corp/repo/index.json")
        {
            Credential = new AuthCredential("s3cr3t", CredentialScheme.BasicPassword, username)
        };

    [Test]
    public async Task ToDetectorDescriptor_KeepsTheBasicUsername()
    {
        var credential = Basic("svc").ToDetectorDescriptor().Credential;

        await Assert.That(credential.Username).IsEqualTo("svc");
    }

    /// <summary>
    /// Artifactory, Nexus and ProGet check the Basic username, so without it the request sends the anonymous
    /// <c>":token"</c> form and every poll fails.
    /// </summary>
    [Test]
    public async Task ToDetectorDescriptor_ProducesACredentialThatSendsUserColonToken()
    {
        using var request = new HttpRequestMessage();

        Basic("svc").ToDetectorDescriptor().Credential.ApplyTo(request);

        var expected = Convert.ToBase64String("svc:s3cr3t"u8.ToArray());
        await Assert.That(request.Headers.Authorization!.Parameter).IsEqualTo(expected);
    }

    /// <summary>Enrichers call third-party hosts, so the custom header name must not reach them.</summary>
    [Test]
    public async Task ToEnricherDescriptor_DropsTheCustomApiKeyHeader()
    {
        var source = new ConfiguredSource(ScanSourceType.Changelog, "https://github.com/org/repo")
        {
            Credential = new AuthCredential("s3cr3t", CredentialScheme.ApiKey, KeyHeader: "X-Custom-ApiKey")
        };

        await Assert.That(source.ToEnricherDescriptor().Credential.KeyHeader).IsNull();
    }
}
