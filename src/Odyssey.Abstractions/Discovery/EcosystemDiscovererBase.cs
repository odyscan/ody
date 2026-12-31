using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions.Discovery;

/// <summary>
/// Routes each file to its <see cref="IProjectFileDiscoverer"/>, sorts the results by role, and consolidates
/// them to one integration per <c>(ecosystem, identifier)</c>. Work that sends requests belongs in
/// <see cref="EnrichConsolidated"/>, so it runs once per package rather than once per occurrence.
/// </summary>
public abstract class EcosystemDiscovererBase : IEcosystemDiscoverer
{
    private readonly IReadOnlyList<IProjectFileDiscoverer> _discoverers;
    private readonly ActivitySource _activitySource;
    private readonly string _spanName;
    private readonly ILogger _logger;

    protected EcosystemDiscovererBase(
        IEnumerable<IProjectFileDiscoverer> discoverers,
        ActivitySource activitySource,
        string spanName,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(discoverers);
        _discoverers = [.. discoverers];
        _activitySource = activitySource;
        _spanName = spanName;
        _logger = logger;
    }

    /// <inheritdoc />
    public abstract string Ecosystem { get; }

    /// <summary>Decides whether two spellings name the same package. Case-sensitive by default.</summary>
    protected virtual StringComparer IdentifierComparer => StringComparer.Ordinal;

    /// <inheritdoc />
    public async Task<EcosystemDiscovery> DiscoverAsync(
        IReadOnlyList<string> fileKeys,
        IDiscoveryFileProvider provider,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fileKeys);
        ArgumentNullException.ThrowIfNull(provider);

        using var activity = _activitySource.StartActivity(_spanName);

        try
        {
            var found = new Findings();
            foreach (var fileKey in fileKeys)
            {
                ct.ThrowIfCancellationRequested();

                if (_discoverers.FirstOrDefault(d => d.CanHandle(fileKey)) is { } discoverer)
                {
                    await DiscoverFileAsync(fileKey, discoverer, provider, found, ct);
                }
            }

            var declarations = ResolveDeclarations(found.Declarations, found.PropertiesByFile);
            var consolidated = EnrichOrKeep(
                OccurrenceConsolidator.Consolidate(declarations, found.Snapshots, IdentifierComparer), found);
            var trustedDeclarations = found.LockFileFailed ? [.. declarations.Where(d => d.IsFrozen)] : declarations;
            var transitive = TransitivePackages.Of(consolidated, trustedDeclarations, found.Snapshots, IdentifierComparer);

            activity?.SetTag("integration.count", consolidated.Count);
            activity?.SetTag("transitive.count", transitive.Count);
            return new EcosystemDiscovery(consolidated, transitive, found.HasLockFile, found.LockFileFailed)
            {
                FailedManifests = found.FailedManifests,
            };
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
    }

    private async Task DiscoverFileAsync(
        string fileKey,
        IProjectFileDiscoverer discoverer,
        IDiscoveryFileProvider provider,
        Findings found,
        CancellationToken ct)
    {
        var relativePath = provider.GetRelativePath(fileKey);
        found.PropertiesByFile[relativePath] = null;

        string content;
        try
        {
            content = await provider.ReadAllTextAsync(fileKey, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to read '{FilePath}'; skipping.", relativePath);
            found.MarkFailed(discoverer.Role, relativePath);
            return;
        }

        DiscoveryResult result;
        try
        {
            result = await discoverer.DiscoverAsync(content, relativePath, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Discoverer '{Discoverer}' failed on '{FilePath}'; skipping.",
                discoverer.GetType().Name, relativePath);
            found.MarkFailed(discoverer.Role, relativePath);
            return;
        }

        if (result.ParseFailed)
        {
            found.MarkFailed(discoverer.Role, relativePath);
        }

        if (result.IsSupported)
        {
            found.Add(discoverer.Role, relativePath, result);
        }
    }

    /// <summary>
    /// Fills in names, versions and metadata that use a property another file may set, before packages are merged.
    /// <paramref name="propertiesByFile"/> is keyed by relative path; null for a file that could not be read.
    /// Returns the input unchanged by default.
    /// </summary>
    protected virtual IReadOnlyList<DiscoveredIntegration> ResolveDeclarations(
        IReadOnlyList<DiscoveredIntegration> declarations,
        IReadOnlyDictionary<string, IReadOnlyList<DeclaredProperty>?> propertiesByFile) => declarations;

    private IReadOnlyList<ConsolidatedIntegration> EnrichOrKeep(
        IReadOnlyList<ConsolidatedIntegration> consolidated, Findings found)
    {
        try
        {
            return EnrichConsolidated(consolidated, found.Snapshots, found.EnvironmentContexts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex,
                "Enrichment failed for ecosystem '{Ecosystem}'; returning the results without it.", Ecosystem);
            return consolidated;
        }
    }

    /// <summary>
    /// Stamps ecosystem-wide context onto <paramref name="consolidated"/>, such as the lock file format, using the lock
    /// file <paramref name="snapshots"/> that fed it and the <paramref name="environmentContexts"/> (such as
    /// <c>.nvmrc</c>), which resolve onto occurrences by nearest ancestor directory. Returns the input unchanged by
    /// default.
    /// </summary>
    protected virtual IReadOnlyList<ConsolidatedIntegration> EnrichConsolidated(
        IReadOnlyList<ConsolidatedIntegration> consolidated,
        IReadOnlyList<DiscoveredIntegration> snapshots,
        IReadOnlyList<EnvironmentContextFile> environmentContexts) => consolidated;

    private sealed class Findings
    {
        public List<DiscoveredIntegration> Declarations { get; } = [];
        public List<DiscoveredIntegration> Snapshots { get; } = [];
        public List<EnvironmentContextFile> EnvironmentContexts { get; } = [];
        public Dictionary<string, IReadOnlyList<DeclaredProperty>?> PropertiesByFile { get; } = [];
        public bool HasLockFile { get; private set; }
        public bool LockFileFailed { get; private set; }
        public List<string> FailedManifests { get; } = [];

        public void MarkFailed(ManifestRole role, string relativePath)
        {
            if (role == ManifestRole.ResolutionSnapshot)
            {
                LockFileFailed = true;
            }
            else
            {
                FailedManifests.Add(relativePath);
            }
        }

        public void Add(ManifestRole role, string relativePath, DiscoveryResult result)
        {
            PropertiesByFile[relativePath] = result.ParseFailed ? null : result.Properties ?? [];

            switch (role)
            {
                case ManifestRole.EnvironmentContext:
                    if (result.EnvironmentContextValue is { } value)
                    {
                        EnvironmentContexts.Add(new EnvironmentContextFile(relativePath, value));
                    }

                    break;

                case ManifestRole.ResolutionSnapshot:
                    HasLockFile = true;
                    Snapshots.AddRange(result.Integrations);
                    break;

                default:
                    Declarations.AddRange(result.Integrations);
                    break;
            }
        }
    }
}
