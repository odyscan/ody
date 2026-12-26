using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// Detects a package's versions through the V3 Registration resource. <see cref="SourceDescriptor.Url"/> is
/// the feed's service index URL.
/// </summary>
internal sealed class NuGetVersionDetector(
    INuGetServiceIndex serviceIndex,
    ILogger<NuGetVersionDetector> logger) : IVersionDetector
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <inheritdoc/>
    public async Task<VersionDetection> DetectVersionsAsync(
        SourceDescriptor source,
        ScanContext context,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(source.PackageId))
        {
            logger.LogWarning(
                "Skipping the NuGet version check for source '{Url}': PackageId is not set.",
                source.SafeUrl);
            return VersionDetection.None;
        }

        using var activity = NuGetTelemetry.Source.StartActivity(NuGetTelemetry.DetectSpanName);
        activity?.SetTag("integration.name", context.IntegrationName);
        activity?.SetTag("package.name", source.PackageId);
        activity?.SetTag("registry.url", source.SafeUrl);
        activity?.SetTag("scan.type", context.AfterVersion is null ? "initial" : "incremental");

        try
        {
            logger.LogDebug(
                "Detecting NuGet versions for package '{PackageId}' from '{ServiceIndexUrl}'",
                source.PackageId, source.SafeUrl);

            var client = await serviceIndex.GetRegistrationClientAsync(
                source.Url, source.Credential, cancellationToken);

            var metadata = await client.GetAllVersionsAsync(source.PackageId, cancellationToken);

            var newVersions = VersionNormalizer.NewerThan(metadata, m => m.Version, context.AfterVersion);

            var pastTheBaseline = newVersions.Select(m => m.Version).ToHashSet(StringComparer.Ordinal);

            if (!context.IncludePrerelease)
                newVersions = [.. newVersions.Where(m => !m.IsPrerelease)];

            var candidates = metadata.Where(m => !pastTheBaseline.Contains(m.Version));

            List<VersionInfo> results =
            [
                .. newVersions.Select(m => ToVersionInfo(m, isRestatementCandidate: false)),
                .. candidates.Select(m => ToVersionInfo(m, isRestatementCandidate: true)),
            ];

            activity?.SetTag("version.count", results.Count);
            activity?.SetTag("version.new_count", newVersions.Count);
            activity?.SetTag("prerelease.included", context.IncludePrerelease);
            if (newVersions.Count > 0)
                activity?.SetTag("version.detected", newVersions[^1].Version);

            logger.LogInformation(
                "Found {Count} new NuGet versions for '{PackageId}' and kept {CandidateCount} to restate " +
                "(after '{AfterVersion}', prereleases {Prerelease})",
                newVersions.Count, source.PackageId, results.Count - newVersions.Count,
                context.AfterVersion ?? "none",
                context.IncludePrerelease ? "included" : "excluded");

            var stillTheRegistrysWholeList = metadata.Count > 0 && results.Count == metadata.Count;
            return new VersionDetection(results, Enumerated: stillTheRegistrysWholeList);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private static VersionInfo ToVersionInfo(NuGetVersionMetadata m, bool isRestatementCandidate) =>
        new(m.Version, m.PublishedAt, SerializeMetadata(m), isRestatementCandidate) { Homepage = m.Homepage };

    private static string SerializeMetadata(NuGetVersionMetadata m)
    {
        var standing = m.IsListed ? RegistryStandingBag.OfferedNode : RegistryStandingBag.DelistedNode;

        return JsonSerializer.Serialize(new NuGetMetadataWrapper(m.Bounded(), standing), JsonOptions);
    }

    private sealed record NuGetMetadataWrapper(
        [property: JsonPropertyName(NuGetEcosystem.Key)] NuGetVersionMetadata Nuget,
        [property: JsonPropertyName(RegistryStandingBag.Namespace)] RegistryStandingBag.Node Odyssey);
}
