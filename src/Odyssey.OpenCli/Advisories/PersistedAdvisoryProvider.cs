using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Telemetry;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Advisories;

/// <summary>
/// Reads the advisory set <see cref="AdvisoryScanPass"/> stored for a <c>(ecosystem, identifier, version)</c>.
/// No network calls.
/// </summary>
internal sealed class PersistedAdvisoryProvider(
    AdvisoryStore advisories, Ecosystems ecosystems, ILogger<PersistedAdvisoryProvider> logger)
    : ISecurityAdvisoryProvider
{
    /// <inheritdoc />
    public async Task<AdvisoryLookup> GetAdvisoriesAsync(
        string ecosystem,
        string identifier,
        string version,
        Guid? integrationId,
        CancellationToken cancellationToken)
    {
        _ = integrationId;

        if (!ecosystems.IsOsvIndexed(ecosystem)
            || string.IsNullOrWhiteSpace(identifier)
            || string.IsNullOrWhiteSpace(version))
        {
            return AdvisoryLookup.Clean;
        }

        var set = await advisories.GetSetAsync(ecosystem, identifier, version, cancellationToken).ConfigureAwait(false);
        if (set is null)
        {
            logger.LogDebug(
                "No stored advisory result for {Ecosystem}/{Identifier}@{Version}, which OSV covers; reporting it as not checked.",
                ecosystem, identifier, version);
            return AdvisoryLookup.Unavailable;
        }

        if (set.Stale)
        {
            logger.LogDebug(
                "Stored advisory result for {Ecosystem}/{Identifier}@{Version} is older than the last check; reporting it as not checked.",
                ecosystem, identifier, version);
            return AdvisoryLookup.Unavailable;
        }

        return set.Advisories.Count == 0
            ? AdvisoryLookup.Clean
            : AdvisoryLookup.Found(Scorable(set.Advisories));
    }

    /// <summary>
    /// Holds stored CVSS scores to 0-10 on read: a row stored before the bound existed carries whatever the
    /// feed sent. Only the number is dropped; the band stays.
    /// </summary>
    private IReadOnlyList<SecurityAdvisory> Scorable(IReadOnlyList<SecurityAdvisory> advisories)
    {
        var bounded = new List<SecurityAdvisory>(advisories.Count);
        foreach (var advisory in advisories)
        {
            if (advisory.CvssScore is double score && !CvssSeverity.IsScorable(score))
            {
                logger.LogWarning(
                    "Stored advisory {AdvisoryId} has a CVSS score of {Score}, outside 0-10; dropping the score and keeping the band.",
                    advisory.Id, score);
                OdysseyMetrics.RecordAdvisoryBound("cvss_score", "cleared", "persisted");
                bounded.Add(advisory with { CvssScore = null });
                continue;
            }

            bounded.Add(advisory);
        }

        return bounded;
    }
}
