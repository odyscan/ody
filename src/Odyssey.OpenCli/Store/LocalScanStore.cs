using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Store;

/// <summary>
/// The <see cref="IScanStore"/> the CLI's <see cref="ScanPipeline"/> runs on: scan targets from the
/// <see cref="ILocalStore"/> inventory, and the known version set in the same workspace database. Each
/// integration gets one registry source for its stored feed, polled with the developer's <c>nuget.config</c> or
/// <c>.npmrc</c> credential, or anonymously. Source state is not stored; the instance holds no per-integration state.
/// </summary>
internal sealed partial class LocalScanStore : IScanStore
{
    /// <summary>The registry <see cref="ScanSourceType"/> for each ecosystem the CLI can poll.</summary>
    /// <remarks>
    /// Not derived from the ecosystem string: the ecosystem picks the detector, while the type picks the
    /// enricher, the rate limit and the log name. The two spellings already differ for rest-api.
    /// </remarks>
    private static readonly Dictionary<string, ScanSourceType> RegistrySourceTypes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [NuGetEcosystem.Key] = ScanSourceType.NuGet,
            [NpmEcosystem.Key] = ScanSourceType.Npm,
        };

    private static readonly ScanSourceType[] EnrichmentSourceTypes =
    [
        ScanSourceType.GitHubReleases,
        ScanSourceType.Changelog,
        ScanSourceType.Rss,
    ];

    private readonly ILocalStore _localStore;
    private readonly IntegrationVersionStore _versions;
    private readonly FeedCredentialResolver _credentialResolver;
    private readonly AmbientGitHubTokenReader _ambientGitHubToken;

    public LocalScanStore(
        ILocalStore localStore,
        IntegrationVersionStore versions,
        FeedCredentialResolver credentialResolver,
        AmbientGitHubTokenReader ambientGitHubToken)
    {
        ArgumentNullException.ThrowIfNull(localStore);
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(credentialResolver);
        ArgumentNullException.ThrowIfNull(ambientGitHubToken);

        _localStore = localStore;
        _versions = versions;
        _credentialResolver = credentialResolver;
        _ambientGitHubToken = ambientGitHubToken;
    }

    /// <inheritdoc />
    public async Task<ScanTarget?> LoadScanTargetAsync(Guid integrationId, CancellationToken ct)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.load");
        activity?.SetTag("integration.id", integrationId.ToString());

        var entry = await _localStore.FindIntegrationByIdAsync(integrationId, ct).ConfigureAwait(false);
        if (entry is null || !IsScannableEcosystem(entry.Ecosystem))
        {
            return null;
        }

        if (string.IsNullOrEmpty(entry.ResolvedFeedUrl))
        {
            activity?.SetTag("scanstore.skip_reason", "empty_feed");
            return null;
        }

        var latestKnownVersion = string.IsNullOrEmpty(entry.ResolvedVersion) ? null : entry.ResolvedVersion;
        var registryCredential = await _credentialResolver.ResolveForAsync(entry, _localStore.ListOccurrencesAsync, ct)
            .ConfigureAwait(false);
        var enrichmentSources = await LoadEnrichmentSourcesAsync(entry, ct).ConfigureAwait(false);

        activity?.SetTag("ecosystem", entry.Ecosystem);
        activity?.SetTag("package", entry.Identifier);
        activity?.SetTag("enrichment.source.count", enrichmentSources.Count);

        return new ScanTarget(
            entry.Id,
            entry.Identifier,
            entry.Ecosystem,
            entry.Identifier,
            latestKnownVersion,
            [RegistrySource(entry, registryCredential), .. enrichmentSources])
        {
            TracksPrerelease = VersionNormalizer.IsPrerelease(latestKnownVersion),
        };
    }

    /// <inheritdoc />
    public async Task<Guid> GetOrCreateVersionIdAsync(
        Guid integrationId, string? version, CancellationToken ct)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.latest_known_version.get_or_create");
        activity?.SetTag("integration.id", integrationId.ToString());

        if (string.IsNullOrWhiteSpace(version))
        {
            return DeriveSentinelLatestKnownVersionId(integrationId);
        }

        return await _versions.GetOrCreateVersionIdAsync(integrationId, version, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, IntegrationVersion>> GetExistingVersionsAsync(
        Guid integrationId, IReadOnlyList<string> versionStrings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionStrings);

        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.versions.get_existing");
        activity?.SetTag("integration.id", integrationId.ToString());
        activity?.SetTag("requested.count", versionStrings.Count);

        return await _versions.GetExistingVersionsAsync(integrationId, versionStrings, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetVersionStringsAsync(Guid integrationId, CancellationToken ct)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.versions.get_strings");
        activity?.SetTag("integration.id", integrationId.ToString());

        var versions = await _versions.GetVersionStringsAsync(integrationId, ct).ConfigureAwait(false);
        activity?.SetTag("held.count", versions.Count);
        return versions;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, StoredVersionMetadata>> GetVersionMetadataAsync(
        Guid integrationId, IReadOnlyList<string> versionStrings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionStrings);

        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.versions.get_metadata");
        activity?.SetTag("integration.id", integrationId.ToString());
        activity?.SetTag("requested.count", versionStrings.Count);

        return await _versions.GetVersionMetadataAsync(integrationId, versionStrings, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, NotesAwaitingRetry>> ClaimVersionsAwaitingNotesAsync(
        Guid integrationId, DateTime storedSince, EnrichmentKind kindBelow, bool includePrerelease, int limit,
        CancellationToken ct)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.versions.claim_awaiting_notes");
        activity?.SetTag("integration.id", integrationId.ToString());

        return await _versions.ClaimVersionsAwaitingNotesAsync(
            integrationId, storedSince, kindBelow, includePrerelease, limit, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<VersionTransition>> GetExistingTransitionsAsync(
        Guid integrationId, IReadOnlySet<Guid> toVersionIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(toVersionIds);

        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.transitions.get_existing");
        activity?.SetTag("integration.id", integrationId.ToString());

        return await _versions.GetExistingTransitionsAsync(integrationId, toVersionIds, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IntegrationVersion?> GetVersionByIdAsync(Guid versionId, CancellationToken ct)
    {
        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.versions.get_by_id");

        return await _versions.GetVersionByIdAsync(versionId, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The floor is read from the workspace on every scan, not cached, so there is nothing to advance here.
    /// </remarks>
    public async Task PersistVersionsAndTransitionsAsync(
        Guid integrationId,
        IReadOnlyList<IntegrationVersion> versions,
        IReadOnlyList<VersionTransition> newTransitions,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(newTransitions);

        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.persist");
        activity?.SetTag("integration.id", integrationId.ToString());
        activity?.SetTag("version.count", versions.Count);
        activity?.SetTag("transition.count", newTransitions.Count);

        await _versions
            .PersistVersionsAndTransitionsAsync(integrationId, versions, newTransitions, ct)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ApplyRestatementsAsync(
        Guid integrationId, IReadOnlyList<VersionRestatement> restatements, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(restatements);

        if (restatements.Count == 0)
            return;

        using var activity = OpenCliTelemetry.Source.StartActivity("scanstore.restatements.apply");
        activity?.SetTag("integration.id", integrationId.ToString());
        activity?.SetTag("restatement.count", restatements.Count);

        await _versions.ApplyRestatementsAsync(integrationId, restatements, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A no-op: the CLI rebuilds its sources on every scan, so there is no row to update.
    /// </remarks>
    public Task PersistSourceStatesAsync(IReadOnlyList<ScanSourceState> sources, CancellationToken ct) =>
        Task.CompletedTask;

    /// <inheritdoc />
    /// <remarks>
    /// A no-op: only an <c>IPreScanStep</c> rewrites or adds sources, and the CLI registers none.
    /// </remarks>
    public Task PersistProbedSourcesAsync(
        IReadOnlyList<ScanSourceState> rewritten, IReadOnlyList<ScanSourceState> added, CancellationToken ct) =>
        Task.CompletedTask;

    /// <summary>
    /// Whether the CLI can poll <paramref name="ecosystem"/>. Any other takes the pipeline's not-found path, so the
    /// handler reports a skip instead of "no new versions".
    /// </summary>
    internal static bool IsScannableEcosystem(string ecosystem) =>
        RegistrySourceTypes.ContainsKey(ecosystem);

    private static ScanSourceState RegistrySource(InventoryEntry entry, AuthCredential credential) => new()
    {
        Id = DeriveSourceId(entry.Id),
        Type = RegistrySourceTypes[entry.Ecosystem],
        Ecosystem = entry.Ecosystem,
        Url = entry.ResolvedFeedUrl,
        Credential = credential,
    };

    /// <summary>
    /// The integration's stored enrichment sources as scan sources that only fetch change text. The registry
    /// source stays the only version detector. A type the enrichers cannot handle is skipped.
    /// </summary>
    private async Task<List<ScanSourceState>> LoadEnrichmentSourcesAsync(InventoryEntry entry, CancellationToken ct)
    {
        var stored = await _localStore.ListEnrichmentSourcesAsync(entry.Id, ct).ConfigureAwait(false);
        var ambientGitHubToken = await _ambientGitHubToken.GetCredentialAsync().ConfigureAwait(false);

        var sources = new List<ScanSourceState>();
        foreach (var source in stored)
        {
            if (!EnrichmentSourceTypes.Contains(source.Type))
            {
                continue;
            }

            sources.Add(new ScanSourceState
            {
                Id = DeriveEnrichmentSourceId(entry.Id, source.Url),
                Type = source.Type,
                Ecosystem = string.Empty,
                Url = source.Url,
                Credential = ambientGitHubToken.ForGitHubSource(source.Url),
                FirstVersion = source.FirstVersion,
                EndVersion = source.EndVersion,
            });
        }

        return sources;
    }
}
