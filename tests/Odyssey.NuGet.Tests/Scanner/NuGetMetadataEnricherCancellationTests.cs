using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using Odyssey.Tests.Common;

namespace Odyssey.NuGet.Scanner.Tests;

/// <summary>
/// Both reads are gated on the caller's token, not the exception type: HttpClient raises its own timeout as a
/// <see cref="TaskCanceledException"/>, which costs only the read, while the caller's cancellation stops the scan.
/// </summary>
public sealed class NuGetMetadataEnricherCancellationTests
{
    private static readonly NuGetVersionMetadata Deprecated = new(
        Version: "1.0.0",
        PublishedAt: null,
        IsPrerelease: false,
        IsListed: true,
        IsDeprecated: true,
        DeprecationMessage: "Use v2",
        AlternatePackageId: string.Empty,
        LicenseExpression: null,
        TargetFrameworks: [],
        DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>());

    private static SourceDescriptor MakeSource() =>
        new(ScanSourceType.NuGet, "https://api.nuget.org/v3/index.json", AuthCredential.None, PackageId: "Newtonsoft.Json");

    [Test]
    public async Task EnrichVersionAsync_ReleaseNotesReadTimesOut_FallsThroughToTheDeprecationLineWithAWarning()
    {
        var logger = new CapturingLogger<NuGetMetadataEnricher>();
        var enricher = new NuGetMetadataEnricher(
            new FakeServiceIndex(new FakeRegistrationClient([Deprecated])),
            new FailingReleaseNotesProvider(_ => new TaskCanceledException("timed out")),
            logger);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result!.Text).Contains("Deprecated");
        await Assert.That(logger.Entries.Single(e => e.Level == LogLevel.Warning).Exception).IsTypeOf<TaskCanceledException>();
    }

    [Test]
    public async Task EnrichVersionAsync_ReleaseNotesReadCancelledByTheCaller_Throws()
    {
        using var cts = new CancellationTokenSource();
        var enricher = new NuGetMetadataEnricher(
            new FakeServiceIndex(new FakeRegistrationClient([Deprecated])),
            new FailingReleaseNotesProvider(_ => CancelThen(cts)),
            new CapturingLogger<NuGetMetadataEnricher>());

        await Assert.That(async () => await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task EnrichVersionAsync_RegistrationReadTimesOut_ReturnsNullWithAWarning()
    {
        var logger = new CapturingLogger<NuGetMetadataEnricher>();
        var enricher = new NuGetMetadataEnricher(
            new FailingServiceIndex(() => new TaskCanceledException("timed out")),
            new FakeReleaseNotesProvider(null),
            logger);

        var result = await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, CancellationToken.None);

        await Assert.That(result).IsNull();
        await Assert.That(logger.Entries.Single(e => e.Level == LogLevel.Warning).Exception).IsTypeOf<TaskCanceledException>();
    }

    [Test]
    public async Task EnrichVersionAsync_RegistrationReadCancelledByTheCaller_Throws()
    {
        using var cts = new CancellationTokenSource();
        var enricher = new NuGetMetadataEnricher(
            new FailingServiceIndex(() => CancelThen(cts)),
            new FakeReleaseNotesProvider(null),
            new CapturingLogger<NuGetMetadataEnricher>());

        await Assert.That(async () => await enricher.EnrichVersionAsync(MakeSource(), "1.0.0", null, cts.Token))
            .Throws<OperationCanceledException>();
    }

    private static OperationCanceledException CancelThen(CancellationTokenSource caller)
    {
        caller.Cancel();
        return new OperationCanceledException(caller.Token);
    }

    private sealed class FailingReleaseNotesProvider(Func<string, Exception> failure) : INuGetReleaseNotesProvider
    {
        public Task<NuGetReleaseNotes?> GetReleaseNotesAsync(
            string serviceIndexUrl, string packageId, string version,
            AuthCredential credential, CancellationToken cancellationToken) =>
            throw failure(version);
    }

    private sealed class FailingServiceIndex(Func<Exception> failure) : INuGetServiceIndex
    {
        public Task<INuGetRegistrationClient> GetRegistrationClientAsync(
            string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken) =>
            throw failure();

        public Task<INuGetSearchClient> GetSearchClientAsync(
            string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<INuGetPackageDetailsClient> GetMetadataClientAsync(
            string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string> GetRegistrationsBaseUrlAsync(
            string serviceIndexUrl, AuthCredential credential, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
