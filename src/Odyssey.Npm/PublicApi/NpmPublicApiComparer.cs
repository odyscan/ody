using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Scanner;

namespace Odyssey.Npm.PublicApi;

/// <summary>Compares the type definitions in an npm package's two versions.</summary>
internal sealed class NpmPublicApiComparer(
    NpmRegistryClient registry, NpmPackageDownloader downloader, ILogger<NpmPublicApiComparer> logger) : IPublicApiComparer
{
    /// <summary>What every gzip file starts with.</summary>
    private static ReadOnlySpan<byte> GzipMark => [0x1f, 0x8b];

    /// <inheritdoc />
    public string Ecosystem => NpmEcosystem.Key;

    /// <inheritdoc />
    public async Task<PublicApiComparison?> CompareAsync(
        SourceDescriptor registrySource, string fromVersion, string toVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registrySource);
        if (registrySource.PackageId is not { } packageId)
            return null;

        try
        {
            if (await ReadAsync(registrySource, packageId, fromVersion, cancellationToken) is not { } was)
                return null;

            if (was.Paths.Count == 0)
                return PublicApiComparison.None;

            if (await ReadAsync(registrySource, packageId, toVersion, cancellationToken) is not { } now)
                return null;

            return now.Paths.Count == 0
                ? PublicApiComparison.Impossible("the new version has no type definitions")
                : PackageFileException.Guard(toVersion, () => new PackageApiComparison(was, now).Run(), cancellationToken).WithinLimit();
        }
        catch (PackageFileException ex)
        {
            logger.LogInformation(ex, "Could not compare the public API of {PackageId}.", packageId);
            return PublicApiComparison.Impossible(ex.Message);
        }
    }

    /// <summary>The public API of one version, or null when the registry does not serve it. One without type definitions has no paths.</summary>
    private async Task<PackageApi?> ReadAsync(
        SourceDescriptor registrySource, string packageId, string version, CancellationToken cancellationToken)
    {
        var document = await registry.GetVersionMetadataAsync(
            registrySource.Url, packageId, version, registrySource.Credential, cancellationToken);
        if (document is null
            || await downloader.DownloadAsync(registrySource, version, document.Dist?.Tarball, cancellationToken) is not { } package)
        {
            return null;
        }

        return package.AsSpan().StartsWith(GzipMark)
            ? PackageFileException.Guard(
                version, () => new PackageApi(packageId, PackageFiles.Read(package, cancellationToken), cancellationToken), cancellationToken)
            : throw new HttpRequestException("The registry answered with something other than a package file.");
    }
}
