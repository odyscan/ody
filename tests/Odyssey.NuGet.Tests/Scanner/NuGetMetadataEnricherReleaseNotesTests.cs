using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using Odyssey.Abstractions.Scanner;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Scanner.Tests;

public sealed class NuGetMetadataEnricherReleaseNotesTests
{
    private static NuGetVersionMetadata MakeVersion(
        string version,
        bool isDeprecated = false,
        string? deprecationMessage = null) =>
        new(
            Version: version,
            PublishedAt: DateTime.UtcNow,
            IsPrerelease: false,
            IsListed: true,
            IsDeprecated: isDeprecated,
            DeprecationMessage: deprecationMessage,
            AlternatePackageId: string.Empty,
            LicenseExpression: null,
            TargetFrameworks: [],
            DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>()
        );

    private static SourceDescriptor MakeSource(string packageId = "Newtonsoft.Json") =>
        new(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None, PackageId: packageId);

    private static NuGetMetadataEnricher CreateEnricher(
        INuGetReleaseNotesProvider releaseNotesProvider,
        INuGetRegistrationClient? registrationClient = null,
        ILogger<NuGetMetadataEnricher>? logger = null)
    {
        var client = registrationClient ?? new FakeRegistrationClient([]);
        return new NuGetMetadataEnricher(
            new FakeServiceIndex(client),
            releaseNotesProvider,
            logger ?? NullLogger<NuGetMetadataEnricher>.Instance);
    }

    [Test]
    public async Task EnrichVersionAsync_ReleaseNotesContent_ReturnsEnrichmentWithContent()
    {
        var provider = new FakeReleaseNotesProvider("## v1.0.0\n- Fix bug");
        var enricher = CreateEnricher(provider);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.SourceType.Word).IsEqualTo("nuget");
        await Assert.That(result.Kind).IsEqualTo(EnrichmentKind.RegistryMetadata);
        await Assert.That(result.Text).IsEqualTo("## v1.0.0\n- Fix bug");
    }

    [Test]
    public async Task EnrichVersionAsync_ReleaseNotesFetchedFromAUrl_CarriesTheUrl()
    {
        const string url = "https://github.com/owner/repo/blob/v1.0.0/CHANGELOG.md";
        var enricher = CreateEnricher(new FakeReleaseNotesProvider("## v1.0.0\n- Fix bug", url));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Url).IsEqualTo(url);
    }

    [Test]
    public async Task EnrichVersionAsync_NotesFromTheVersionsPlaceOnAPage_KeepTheirKind()
    {
        var enricher = CreateEnricher(
            new FakeReleaseNotesProvider("### 1.0.0", "https://example.com/history", EnrichmentKind.ChangelogSection));

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result?.Kind).IsEqualTo(EnrichmentKind.ChangelogSection)
            .Because("weaker notes would be asked for again on every scan");
    }

    [Test]
    public async Task EnrichVersionAsync_ReleaseNotesAbsentNonDeprecated_ReturnsNull()
    {
        var client = new FakeRegistrationClient([MakeVersion("1.0.0", isDeprecated: false)]);
        var provider = new FakeReleaseNotesProvider(null);
        var enricher = CreateEnricher(provider, client);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task EnrichVersionAsync_ReleaseNotesAbsentDeprecated_ReturnsDeprecationText()
    {
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0", isDeprecated: true, deprecationMessage: "Use v2")
        ]);
        var provider = new FakeReleaseNotesProvider(null);
        var enricher = CreateEnricher(provider, client);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("Deprecated");
        await Assert.That(result.Text).Contains("Use v2");

        await Assert.That(result.Kind).IsEqualTo(EnrichmentKind.RegistryMetadata);
    }

    [Test]
    public async Task EnrichVersionAsync_NullPackageId_ReturnsNullWithoutCallingProvider()
    {
        var provider = new FakeReleaseNotesProvider("some content");
        var enricher = CreateEnricher(provider);
        var source = new SourceDescriptor(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None);

        var result = await enricher.EnrichVersionAsync(source, "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(provider.CallCount).IsEqualTo(0);
    }

    [Test]
    public async Task EnrichVersionAsync_ProviderThrows_LogsWarningAndFallsThrough()
    {
        var gaps = ReadGaps.Track();
        var client = new FakeRegistrationClient([
            MakeVersion("1.0.0", isDeprecated: true, deprecationMessage: "Use v2")
        ]);
        var provider = new ThrowingReleaseNotesProvider();
        var logger = new CapturingLogger<NuGetMetadataEnricher>();
        var enricher = CreateEnricher(provider, client, logger);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Text).Contains("Deprecated");
        await Assert.That(logger.Entries.Single(e => e.Level == LogLevel.Warning).Exception)
            .IsTypeOf<HttpRequestException>();
        await Assert.That(gaps.Any).IsTrue();
    }

    private sealed class ThrowingReleaseNotesProvider : INuGetReleaseNotesProvider
    {
        public Task<NuGetReleaseNotes?> GetReleaseNotesAsync(
            string serviceIndexUrl, string packageId, string version,
            AuthCredential credential, CancellationToken cancellationToken) =>
            throw new HttpRequestException("simulated failure");
    }
}
