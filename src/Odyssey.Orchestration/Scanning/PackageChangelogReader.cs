using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Security.CredentialTrust;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Reads the changelog a published package ships, for a version no source gave a changelog section. Read anonymously,
/// and not a source: a failure is logged and charged to no one.
/// </summary>
/// <remarks>One per scan.</remarks>
internal sealed class PackageChangelogReader(
    IReadOnlyList<(SourceDescriptor RegistrySource, IPackageChangelogLocator Locator)> locators,
    IVersionEnricher? enricher,
    TimeProvider clock,
    ILogger logger)
{
    /// <summary>
    /// Lookups that found no changelog file after which the scan stops looking, so a package that never ships one
    /// does not cost a listing per version. Versions go oldest first, and older ones are the likelier to ship none.
    /// </summary>
    internal const int MaxLookupsWithoutChangelog = 50;

    private readonly FallbackReads _reads = new("package changelogs", clock, logger);

    private int _lookupsWithoutChangelog;

    /// <summary>
    /// <paramref name="versions"/> with the package changelog's section added to those whose notes hold no changelog
    /// section or release of their own. Several are looked up at once, but never more than
    /// <see cref="MaxLookupsWithoutChangelog"/> has room for, so it stops at the same version as one at a time would.
    /// </summary>
    public async Task<IReadOnlyList<VersionAnswer>> AddToAsync(
        IReadOnlyList<VersionAnswer> versions, CancellationToken cancellationToken)
    {
        if (enricher is null || locators.Count == 0)
            return versions;

        VersionAnswer[] all = [.. versions];
        int[] without = [.. all.Index().Where(v => !v.Item.Notes.Any(n => !n.Kind.IsWeak)).Select(v => v.Index)];
        for (var read = 0; read < without.Length;)
        {
            var batch = without.AsSpan(read, Math.Min(BatchSize(read), without.Length - read)).ToArray();
            await Task.WhenAll(batch.Select(async index => all[index] = await AddSectionAsync(all[index], cancellationToken)));
            read += batch.Length;
        }

        return all;
    }

    private int BatchSize(int alreadyRead) => alreadyRead < FallbackReads.MaxFailedVersions
        ? 1
        : Math.Clamp((MaxLookupsWithoutChangelog - _lookupsWithoutChangelog) / locators.Count, 1, EnrichmentRun.VersionsAtOnce);

    private async Task<VersionAnswer> AddSectionAsync(VersionAnswer version, CancellationToken cancellationToken)
    {
        var gaps = ReadGaps.Track();
        var notes = await ReadSectionAsync(version.Notes, version.Version, cancellationToken);
        return version with
        {
            Notes = notes,
            MayHaveMissedNotes = version.MayHaveMissedNotes || _reads.MayHaveMissed(version.Version),
            HasReadGap = version.HasReadGap || gaps.Any,
        };
    }

    private async Task<List<VersionEnrichment>> ReadSectionAsync(
        List<VersionEnrichment> notes, string versionString, CancellationToken cancellationToken)
    {
        foreach (var (registrySource, locator) in locators)
        {
            if (_reads.MayHaveMissed(versionString) || _lookupsWithoutChangelog >= MaxLookupsWithoutChangelog)
                return notes;

            string? url = null;
            var section = await _reads.ReadAsync(
                $"The changelog in package {registrySource.PackageId}",
                versionString,
                async () =>
                {
                    url ??= await FindFileAsync(registrySource, locator, versionString, cancellationToken);
                    return url is null ? null : await ReadFileAsync(url, versionString, cancellationToken);
                },
                cancellationToken);
            if (section is not null)
                return [section, .. notes];
        }

        return notes;
    }

    private async Task<string?> FindFileAsync(
        SourceDescriptor registrySource, IPackageChangelogLocator locator, string versionString, CancellationToken cancellationToken)
    {
        var url = await locator.FindAsync(registrySource, versionString, cancellationToken);
        if (url is null)
            Interlocked.Increment(ref _lookupsWithoutChangelog);
        return url;
    }

    private Task<VersionEnrichment?> ReadFileAsync(string url, string versionString, CancellationToken cancellationToken) =>
        enricher!.EnrichVersionAsync(
            new SourceDescriptor(ScanSourceType.Changelog, url, AuthCredential.None),
            versionString,
            releasedAt: null,
            cancellationToken);
}
