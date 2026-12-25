using System.Net;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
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
    /// <summary>The limit on one version's package file.</summary>
    internal const int MaxPackageBytes = 100 * 1024 * 1024;

    /// <summary>The limit on what is kept and shown. Only a package made to fill the disk has more names to lose.</summary>
    internal const int MaxResultLength = 5_000_000;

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
            return before is null ? null : Compare((fromVersion, before), (toVersion, after));
        }
        catch (PackageFileException ex)
        {
            logger.LogInformation(ex, "Could not compare the public API of {PackageId}.", registrySource.PackageId);
            return PublicApiComparison.Impossible(ex.Message);
        }
    }

    /// <summary>A package that never had assemblies, such as one with only analyzers, has no API to compare.</summary>
    private static PublicApiComparison Compare(
        (string Version, PackageLibraries Files) before, (string Version, PackageLibraries Files) after)
    {
        if (before.Files.IsEmpty)
            return PublicApiComparison.None;

        if (after.Files.IsEmpty)
            return PublicApiComparison.Impossible("the new version has no assemblies");

        if (before.Files.Frameworks.Count == 0 || after.Files.Frameworks.Count == 0)
            return PublicApiComparison.Impossible("the assemblies name no target framework");

        if (PackageLibraries.SharedFramework(before.Files, after.Files) is not { } framework)
            return PublicApiComparison.Impossible("no target framework can use both versions");

        var now = Readable(after.Version, () => after.Files.Read(framework));
        var was = Readable(before.Version, () => before.Files.Read(framework));
        var found = Readable(after.Version, () => was.ComparedTo(now));
        return Length(found) > MaxResultLength
            ? PublicApiComparison.Impossible("the list of removed names is too long")
            : found;
    }

    private static long Length(PublicApiComparison found) =>
        found.Removed.Sum(type => (long)type.Type.Length + type.File.Length + type.Members.Sum(member => (long)member.Length))
        + found.Obsoleted.Sum(line => (long)line.Length);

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
            return Readable(version, () => new PackageLibraries(package));
        }
        catch (ResponseTooLargeException ex)
        {
            throw new PackageFileException(version, $"is over {MaxPackageBytes / (1024 * 1024)} MB", ex);
        }
        catch (PackageFileException ex) when (ex.InnerException is InvalidDataException)
        {
            throw new HttpRequestException("The feed answered with something other than a package file.", ex);
        }
    }

    /// <summary>Reads a package anyone may have made, in which any value may be wrong.</summary>
    private static T Readable<T>(string version, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(CancellationToken.None))
        {
            throw new PackageFileException(version, "could not be read", ex);
        }
    }
}
