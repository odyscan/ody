using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.OpenCli.Advisories;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// Looks up the advisories affecting an integration's version. Every integration is checked, frozen or
/// floating. When the check cannot run, <c>Unavailable</c> is true: reported not-checked, never clean.
/// </summary>
internal sealed class IntegrationAdvisoryCheck(OsvAdvisoryGate advisories, ILogger<IntegrationAdvisoryCheck> logger)
{
    public async Task<(IReadOnlyList<SecurityAdvisory> Advisories, bool Unavailable)> CheckAsync(
        InventoryEntry entry, string version, bool checkAdvisories, CancellationToken ct)
    {
        if (!CanCheck(checkAdvisories, entry, version))
        {
            return ([], true);
        }

        try
        {
            var lookup = await advisories
                .LookupAsync(entry.Ecosystem, entry.Identifier, version, ct)
                .ConfigureAwait(false);
            return (lookup.Advisories, !lookup.Checked);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(ct))
        {
            logger.LogWarning(
                ex,
                "Advisory lookup failed for {Ecosystem}/{Identifier} {Version}; reporting it as not checked.",
                entry.Ecosystem,
                entry.Identifier,
                version);
            return ([], true);
        }
    }

    /// <summary>
    /// Whether the version may be checked against OSV: checks are on (not offline), the version is known, and
    /// the feed is a public registry OSV indexes. A private feed's package name must never leak to OSV.
    /// <paramref name="checkAdvisories"/> is false for an offline run; <paramref name="version"/> is blank when none
    /// was resolved.
    /// </summary>
    private bool CanCheck(bool checkAdvisories, InventoryEntry entry, string version) =>
        checkAdvisories && advisories.IsEligible(entry.Ecosystem, version, entry.ResolvedFeedUrl);
}
