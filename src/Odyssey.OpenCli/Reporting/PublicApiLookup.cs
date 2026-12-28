using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Versioning;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// What an upgrade removes from the package's public API, for one that reaches a later release line. Both packages are
/// downloaded for it, so the answer is kept.
/// </summary>
internal sealed class PublicApiLookup(
    IEnumerable<IPublicApiComparer> comparers, PublicApiStore store, ILogger<PublicApiLookup> logger)
{
    private const string NoDownload = "the package files could not be downloaded; the next scan tries again";

    /// <summary>A comparison holds both package files in memory, up to 200 MB, and packages are scanned at once.</summary>
    internal const int ComparisonsAtOnce = 2;

    private const string Offline = "the scan was offline; the next online scan compares it";

    private readonly IReadOnlyDictionary<string, IPublicApiComparer> _comparers = comparers.ByEcosystem();

    private readonly SemaphoreSlim _comparisons = new(ComparisonsAtOnce);

    /// <summary>The comparison for <paramref name="package"/>'s update; offline, only a kept one is used.</summary>
    public async Task<PublicApiComparison> ForAsync(
        InventoryEntry package, ReportWriteContext context, string fromVersion, string toVersion, CancellationToken cancellationToken)
    {
        if (!ReleaseLine.IsCrossed(fromVersion, toVersion) || !_comparers.TryGetValue(package.Ecosystem, out var comparer))
        {
            return PublicApiComparison.None;
        }

        if (await store.GetAsync(package, fromVersion, toVersion, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            return kept;
        }

        if (!context.CheckAdvisories)
        {
            return PublicApiComparison.Failed(Offline);
        }

        if (await CompareInTurnAsync(comparer, context.Sources, fromVersion, toVersion, cancellationToken).ConfigureAwait(false)
            is not { } found)
        {
            return PublicApiComparison.Failed(NoDownload);
        }

        await store.SaveAsync(package, fromVersion, toVersion, found, cancellationToken).ConfigureAwait(false);
        return found;
    }

    private async Task<PublicApiComparison?> CompareInTurnAsync(
        IPublicApiComparer comparer,
        IReadOnlyList<ConfiguredSource> sources,
        string fromVersion,
        string toVersion,
        CancellationToken cancellationToken)
    {
        await _comparisons.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await comparer
                .FirstAnswerAsync(sources, fromVersion, toVersion, logger, LogLevel.Information, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _comparisons.Release();
        }
    }
}
