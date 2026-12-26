using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.Npm.Scanner;

/// <summary>Detects an npm package's versions from its registry packument.</summary>
/// <remarks>
/// With no <see cref="ScanContext.AfterVersion"/>, it reads the full packument and returns every version. With one, it
/// reads the much smaller abbreviated packument: versions semver-above it are new. The full packument, with their
/// documents and dates, is fetched once, and only when there is one to read. A document it lacks or garbles is fetched alone.
/// </remarks>
internal sealed partial class NpmVersionDetector(
    NpmRegistryClient registryClient,
    ILogger<NpmVersionDetector> logger,
    IOptions<NpmScannerOptions> options) : IVersionDetector
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task<VersionDetection> DetectVersionsAsync(
        SourceDescriptor source,
        ScanContext context,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(source.PackageId))
        {
            logger.LogWarning(
                "Skipping the npm version check for source '{Url}': PackageId is not set.",
                source.SafeUrl);
            return VersionDetection.None;
        }

        using var activity = NpmTelemetry.Source.StartActivity(NpmTelemetry.DetectSpanName);
        activity?.SetTag("integration.name", context.IntegrationName);
        activity?.SetTag("package.name", source.PackageId);
        activity?.SetTag("registry.url", source.SafeUrl);
        activity?.SetTag("scan.type", context.AfterVersion is null ? "initial" : "incremental");
        activity?.SetTag("prerelease.included", context.IncludePrerelease);

        try
        {
            logger.LogDebug(
                "Detecting npm versions for package '{PackageId}' from '{RegistryUrl}' (afterVersion='{AfterVersion}')",
                source.PackageId, source.SafeUrl, context.AfterVersion ?? "none");

            var results = context.AfterVersion is null
                ? await RunInitialScanAsync(source, context, cancellationToken)
                : await RunIncrementalScanAsync(source, context, cancellationToken);

            activity?.SetTag("version.count", results.Versions.Count);
            activity?.SetTag("versions.enumerated", results.Enumerated);
            if (results.Versions.Count > 0)
                activity?.SetTag("version.detected", results.Versions[^1].Version);

            return results;
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private async Task<VersionDetection> RunInitialScanAsync(
        SourceDescriptor source,
        ScanContext context,
        CancellationToken cancellationToken)
    {
        var packument = await registryClient.GetFullPackumentAsync(
            source.Url, source.PackageId!, source.Credential, cancellationToken);

        if (packument?.Versions is null || packument.Versions.Count == 0)
        {
            logger.LogDebug(
                "No versions found for '{PackageId}' at '{RegistryUrl}' (initial scan).",
                source.PackageId, source.SafeUrl);

            return VersionDetection.None;
        }

        var results = new List<VersionInfo>(packument.Versions.Count);
        var dropped = false;

        foreach (var version in packument.Versions.Keys)
        {
            if (!context.IncludePrerelease && VersionNormalizer.IsPrerelease(version))
                continue;

            if (packument.ReadVersion(version, logger) is not { } doc)
            {
                dropped = true;
                continue;
            }

            var publishedAt = ParseTimestamp(packument.Time, version);
            var meta = NpmVersionMetadata.From(doc);
            results.Add(new VersionInfo(version, publishedAt, SerializeMetadata(meta)) { Homepage = doc.Homepage ?? string.Empty });
        }

        logger.LogInformation(
            "Initial scan detected {Count} npm versions for '{PackageId}' (prereleases {Prerelease}).",
            results.Count, source.PackageId, context.IncludePrerelease ? "included" : "excluded");

        return new VersionDetection(results, Enumerated: context.IncludePrerelease && !dropped);
    }

    private async Task<(string Version, NpmVersionDocument? Doc)[]> ReadVersionDocumentsAsync(
        SourceDescriptor source,
        IReadOnlyList<string> versions,
        IReadOnlySet<string> awaited,
        NpmFullPackument? packument,
        CancellationToken cancellationToken)
    {
        using var semaphore = new SemaphoreSlim(options.Value.MaxConcurrentRequests);
        return await Task.WhenAll(versions.Select(async version =>
            (version, packument?.ReadVersion(version, logger)
                ?? await FetchVersionDocumentAsync(source, version, awaited.Contains(version), semaphore, cancellationToken))));
    }

    private async Task<NpmVersionDocument?> FetchVersionDocumentAsync(
        SourceDescriptor source,
        string version,
        bool isAwaited,
        SemaphoreSlim semaphore,
        CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken);
        try
        {
            return await registryClient.GetVersionMetadataAsync(
                source.Url, source.PackageId!, version, source.Credential, cancellationToken);
        }
        catch (Exception ex) when (isAwaited && ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogWarning(
                "The npm registry at {RegistryHost} did not answer for version metadata; restatements have less detail.",
                HostOf(source));
            logger.LogInformation(ex,
                "Version metadata for '{PackageId}@{Version}' could not be read; its restatement will have less detail.",
                source.PackageId, version);
            return null;
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex,
                "Version metadata for '{PackageId}@{Version}' could not be read; skipping it.",
                source.PackageId, version);
            return null;
        }
        finally
        {
            semaphore.Release();
        }
    }

    private static string SerializeDeprecation(string? deprecated) =>
        JsonSerializer.Serialize(
            new NpmDeprecationWrapper(
                new NpmDeprecationDto(
                    IsDeprecated: !string.IsNullOrEmpty(deprecated),
                    DeprecationMessage: string.IsNullOrEmpty(deprecated)
                        ? null
                        : deprecated.Truncated(MetadataBounds.MaxDeprecationMessageLength)),
                RegistryStandingBag.OfferedNode),
            JsonOptions);

    /// <summary>The full packument, or null when it cannot be read: that costs the dates, never a version.</summary>
    private async Task<NpmFullPackument?> ReadFullPackumentAsync(
        SourceDescriptor source,
        CancellationToken cancellationToken)
    {
        try
        {
            var packument = await registryClient.GetFullPackumentAsync(
                source.Url, source.PackageId!, source.Credential, cancellationToken);
            if (packument?.Time is null)
            {
                logger.LogWarning(
                    "The full packument for '{PackageId}' has no publish dates; its new versions get no date.",
                    source.PackageId);
            }

            return packument;
        }
        catch (ResponseTooLargeException ex)
        {
            logger.LogWarning(ex,
                "The full packument for '{PackageId}' is too large to read; its new versions get no date.",
                source.PackageId);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            logger.LogWarning(
                "The npm registry at {RegistryHost} did not answer for publish dates; new versions get no date.",
                HostOf(source));
            logger.LogInformation(ex,
                "The full packument for '{PackageId}' could not be read; its new versions get no date.",
                source.PackageId);
        }

        return null;
    }

    /// <summary>A registry that fails, fails for every package, so its warning names the host and reads the same each time.</summary>
    private static string HostOf(SourceDescriptor source) =>
        Uri.TryCreate(source.Url, UriKind.Absolute, out var url) ? url.Host : source.SafeUrl;

    private static DateTime? ParseTimestamp(Dictionary<string, string>? timeMap, string version)
    {
        if (timeMap is null || !timeMap.TryGetValue(version, out var raw))
            return null;

        return TryParseTimestamp(raw, out var parsed) ? parsed : null;
    }

    private static bool TryParseTimestamp(string raw, out DateTime result)
    {
        return DateTime.TryParse(raw, null,
            DateTimeStyles.AdjustToUniversal |
            DateTimeStyles.AssumeUniversal,
            out result);
    }

    private static string SerializeMetadata(NpmVersionMetadata meta)
    {
        return JsonSerializer.Serialize(
            new NpmMetadataWrapper(meta.Bounded(), RegistryStandingBag.OfferedNode), JsonOptions);
    }

    private sealed record NpmMetadataWrapper(
        [property: JsonPropertyName(NpmEcosystem.Key)] NpmVersionMetadata Npm,
        [property: JsonPropertyName(RegistryStandingBag.Namespace)] RegistryStandingBag.Node Odyssey);

    private sealed record NpmDeprecationWrapper(
        [property: JsonPropertyName(NpmEcosystem.Key)] NpmDeprecationDto Npm,
        [property: JsonPropertyName(RegistryStandingBag.Namespace)] RegistryStandingBag.Node Odyssey);

    private sealed record NpmDeprecationDto(
        [property: JsonPropertyName(NpmVersionMetadataBag.IsDeprecatedKey)] bool IsDeprecated,
        [property: JsonPropertyName(NpmVersionMetadataBag.DeprecationMessageKey)] string? DeprecationMessage);
}
