using Odyssey.Orchestration.Scanning.Models;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Scan;

/// <summary>
/// One integration's scan. VersionsFound includes versions already stored; ReportsCreated includes advisory
/// overrides. Suppressed counts reports held back because the integration is frozen and unaffected; Overrides counts
/// frozen ones an advisory pierced, the frozen part of Vulnerable. NotChecked counts advisory lookups that could not
/// run, frozen or floating. Error is the failure message, and empty unless the scan failed.
/// </summary>
internal sealed record ScanIntegrationResult(
    InventoryEntry Entry,
    int VersionsFound,
    int ReportsCreated,
    int Suppressed,
    int Overrides,
    int NotChecked,
    int Vulnerable,
    ScanIntegrationStatus Status,
    string Error)
{
    public string Error { get; } = Status == ScanIntegrationStatus.Ok && !string.IsNullOrEmpty(Error)
        ? throw new ArgumentException("An ok scan result carries no error.", nameof(Error))
        : Error;

    /// <summary>
    /// Whether the feed was polled anonymously because the trust gate withheld its credential. An <c>ok</c>
    /// integration can still have seen only the public part of its feed.
    /// </summary>
    public bool CredentialWithheld { get; init; }

    /// <summary>Enrichment sources this scan stopped asking.</summary>
    public IReadOnlyList<ParkedSource> Parked { get; init; } = [];

    /// <summary>New versions left without notes, by the reason they have none.</summary>
    public IReadOnlyDictionary<string, int> VersionsWithoutNotes { get; init; } = new Dictionary<string, int>();

    /// <summary>Stored versions this scan found notes for after an earlier scan found none.</summary>
    public int NotesRecovered { get; init; }

    /// <summary>Stored versions whose weak notes this scan replaced with a better kind.</summary>
    public int NotesUpgraded { get; init; }

    /// <summary>Open reports that say something new because this scan read what an earlier one could not.</summary>
    public int ReportsUpdated { get; init; }

    public bool IsFailed => Status == ScanIntegrationStatus.Failed;

    /// <summary>The status as the text and JSON output print it.</summary>
    public string StatusWord => Status switch
    {
        ScanIntegrationStatus.Ok => "ok",
        ScanIntegrationStatus.Failed => "failed",
        _ => throw new InvalidOperationException($"Unknown scan status {Status}."),
    };
}
