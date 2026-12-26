using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed class NuGetMetadataEnricherTests
{
    private static NuGetVersionMetadata MakeVersion(
        string version,
        bool isDeprecated = false,
        string? deprecationMessage = null,
        string alternatePackageId = "") =>
        new(
            Version: version,
            PublishedAt: DateTime.UtcNow,
            IsPrerelease: false,
            IsListed: true,
            IsDeprecated: isDeprecated,
            DeprecationMessage: deprecationMessage,
            AlternatePackageId: alternatePackageId,
            LicenseExpression: null,
            TargetFrameworks: [],
            DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>()
        );

    private static NuGetMetadataEnricher CreateEnricher(INuGetServiceIndex serviceIndex) =>
        new(serviceIndex, new FakeReleaseNotesProvider(null), NullLogger<NuGetMetadataEnricher>.Instance);

    private static SourceDescriptor MakeSource(string packageId = "Newtonsoft.Json") =>
        new(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None, PackageId: packageId);

    [Test]
    public async Task EnrichVersionAsync_DeprecatedVersion_ReturnsDeprecationText()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("12.0.1"),
            MakeVersion("13.0.1", isDeprecated: true, deprecationMessage: "Use Newtonsoft.Json 14+"),
        ]);
        var enricher = CreateEnricher(new FakeServiceIndex(client));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "13.0.1", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.SourceType.Word).IsEqualTo("nuget");
        await Assert.That(result.Text).IsEqualTo("Deprecated: Use Newtonsoft.Json 14+");
    }

    [Test]
    [Arguments(null)]
    [Arguments("   ")]
    public async Task EnrichVersionAsync_DeprecatedVersionWithNoMessage_ReturnsDefaultText(string? message)
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0", isDeprecated: true, deprecationMessage: message),
        ]);
        var enricher = CreateEnricher(new FakeServiceIndex(client));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("Deprecated");
        await Assert.That(result.Text).Contains("no longer maintained");
    }

    [Test]
    public async Task EnrichVersionAsync_OverlongDeprecationMessage_IsKeptWhole()
    {
        var message = new string('x', MetadataBounds.MaxDeprecationMessageLength * 3);
        var client = new FakeRegistrationClient([MakeVersion("1.0.0", isDeprecated: true, deprecationMessage: message)]);
        var enricher = CreateEnricher(new FakeServiceIndex(client));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Text).IsEqualTo($"Deprecated: {message}").Because("only the stored bag is clamped; the enrichment keeps the whole message");
    }

    [Test]
    public async Task EnrichVersionAsync_DeprecatedVersionWithAlternate_IncludesAlternateInText()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.9.1", isDeprecated: true, deprecationMessage: "Legacy",
                alternatePackageId: "PayPalServerSDK"),
        ]);
        var enricher = CreateEnricher(new FakeServiceIndex(client));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.9.1", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("consider migrating to PayPalServerSDK");
    }

    [Test]
    public async Task EnrichVersionAsync_NonDeprecatedVersion_ReturnsNull()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("4.0.1"),
            MakeVersion("4.3.1"),
        ]);
        var enricher = CreateEnricher(new FakeServiceIndex(client));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "4.3.1", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_UnknownVersion_ReturnsNull()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0")]);
        var enricher = CreateEnricher(new FakeServiceIndex(client));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "99.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_NullPackageId_ReturnsNull()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0")]);
        var enricher = CreateEnricher(new FakeServiceIndex(client));
        var source = new SourceDescriptor(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None);

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_ServiceIndexThrows_ReturnsNullAndReportsTheGap()
    {
        var gaps = ReadGaps.Track();
        var serviceIndex = new ThrowingServiceIndex();
        var enricher = CreateEnricher(serviceIndex);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(gaps.Any).IsTrue();
    }

    private sealed class ThrowingServiceIndex : INuGetServiceIndex
    {
        public Task<INuGetRegistrationClient> GetRegistrationClientAsync(
            string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken) =>
            throw new HttpRequestException("simulated network failure");

        public Task<INuGetSearchClient> GetSearchClientAsync(
            string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<INuGetPackageDetailsClient> GetMetadataClientAsync(
            string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<string> GetRegistrationsBaseUrlAsync(
            string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken) =>
            throw new NotImplementedException();
    }
}
