using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.NuGet.Scanner;

namespace Odyssey.NuGet.PublicApi;

/// <summary>Compares the assemblies in a NuGet package's two versions.</summary>
internal sealed class NuGetPublicApiComparer(
    IHttpClientFactory httpClientFactory,
    NuGetServiceIndex serviceIndex,
    ILogger<NuGetPublicApiComparer> logger) : IPublicApiComparer
{
    /// <inheritdoc />
    public string Ecosystem => NuGetEcosystem.Key;

    /// <inheritdoc />
    public async Task<PublicApiComparison?> CompareAsync(
        SourceDescriptor registrySource, string fromVersion, string toVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registrySource);
        try
        {
            using var after = await DownloadAsync(registrySource, toVersion, cancellationToken);
            if (after is null)
                return null;

            using var before = await DownloadAsync(registrySource, fromVersion, cancellationToken);
            return before is null ? null : Compare((fromVersion, before), (toVersion, after), cancellationToken);
        }
        catch (PackageFileException ex)
        {
            logger.LogInformation(ex, "Could not compare the public API of {PackageId}.", registrySource.PackageId);
            return PublicApiComparison.Impossible(ex.Message);
        }
    }

    /// <summary>A package that never had assemblies, such as one with only analyzers, has no API to compare.</summary>
    private static PublicApiComparison Compare(
        (string Version, PackageLibraries Files) before, (string Version, PackageLibraries Files) after, CancellationToken cancellationToken)
    {
        if (before.Files.IsEmpty)
            return PublicApiComparison.None;

        if (after.Files.IsEmpty)
            return PublicApiComparison.Impossible("the new version has no assemblies");

        if (before.Files.Frameworks.Count == 0 || after.Files.Frameworks.Count == 0)
            return PublicApiComparison.Impossible("the assemblies name no target framework");

        if (PackageLibraries.SharedFramework(before.Files, after.Files) is not { } framework)
            return PublicApiComparison.Impossible("no target framework can use both versions");

        var now = PackageFileException.Guard(after.Version, () => after.Files.Read(framework), cancellationToken);
        var was = PackageFileException.Guard(before.Version, () => before.Files.Read(framework), cancellationToken);
        return PackageFileException.Guard(after.Version, () => was.ComparedTo(now), cancellationToken).WithinLimit();
    }

    private async Task<PackageLibraries?> DownloadAsync(
        SourceDescriptor registrySource, string version, CancellationToken cancellationToken)
    {
        if (await serviceIndex.FindPackageAsync(registrySource, version, cancellationToken) is not { } url)
            return null;

        var feed = new NuGetFeed(httpClientFactory, registrySource.Url, registrySource.Credential, logger);
        try
        {
            using var response = await feed.DownloadPackageAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            response.EnsureSuccessStatusCode();
            var package = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            return PackageFileException.Guard(version, () => new PackageLibraries(package), cancellationToken);
        }
        catch (ResponseTooLargeException ex)
        {
            throw PackageFileException.TooBig(version, ex);
        }
        catch (PackageFileException ex) when (ex.InnerException is InvalidDataException)
        {
            throw new HttpRequestException("The feed answered with something other than a package file.", ex);
        }
    }
}
