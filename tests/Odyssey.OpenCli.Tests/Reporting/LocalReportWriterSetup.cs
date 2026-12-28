using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Scanner;
using Odyssey.OpenCli.Advisories;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.OpenCli.Tests.Reporting;

internal static class LocalReportWriterSetup
{
    private static readonly DateTime FirstRelease = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    internal static readonly IVersionMetadataComparer[] Comparers = [new NpmVersionMetadataComparer()];

    internal static OsvAdvisoryGate AdvisoriesFrom(ISecurityAdvisoryProvider provider) =>
        new(provider, BuiltInEcosystems.Facts);

    /// <summary>The public feed <c>discover</c> records with no config, so the advisory lookup is eligible.</summary>
    internal static string DefaultPublicFeed(string ecosystem) =>
        string.Equals(ecosystem, "npm", StringComparison.OrdinalIgnoreCase)
            ? "https://registry.npmjs.org/"
            : "https://api.nuget.org/v3/index.json";

    internal static IReadOnlyDictionary<string, RegistryStanding> Standing(string version, RegistryStanding standing) =>
        new Dictionary<string, RegistryStanding>(StringComparer.Ordinal) { [version] = standing };

    /// <summary>A context with one new version. Whether it is frozen comes from the seeded occurrence.</summary>
    internal static ReportWriteContext SingleDeltaContext(Guid integrationId, string latestKnownVersion, string toVersion) =>
        ReportContexts.WithTransitions(
            integrationId,
            latestKnownVersion,
            new[] { new VersionDelta(toVersion, new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc), Array.Empty<VersionEnrichment>(), null) },
            new Dictionary<string, Guid> { [toVersion] = Guid.NewGuid() });

    /// <summary>A scan that found <paramref name="versions"/>, released a day apart in the order given.</summary>
    internal static ReportWriteContext NewVersions(Guid integrationId, string current, params string[] versions) =>
        ReportContexts.WithTransitions(
            integrationId,
            current,
            [.. versions.Select((version, day) => new VersionDelta(version, FirstRelease.AddDays(day), [], null))],
            versions.ToDictionary(version => version, _ => Guid.NewGuid()));

    /// <summary>The same scan, which concluded <paramref name="withdrawn"/> on one of the versions.</summary>
    internal static ReportWriteContext NewVersionsWithStanding(
        Guid integrationId, string current, (string Version, RegistryStanding Standing) withdrawn, params string[] versions) =>
        NewVersions(integrationId, current, versions) with { Standing = Standing(withdrawn.Version, withdrawn.Standing) };
}
