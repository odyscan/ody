using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Abstractions.Scanner;

namespace Odyssey.Orchestration.Scanning.Models;

/// <summary>
/// A source's state during one scan. The pipeline updates its failure tracking in place, and an
/// <see cref="IScanStore"/> saves it afterwards.
/// </summary>
public sealed class ScanSourceState
{
    private const int UnreachableAfterFailures = 5;

    public required Guid Id { get; init; }

    public required ScanSourceType Type { get; init; }

    /// <summary>
    /// The ecosystem key detection resolves on, or empty for a source that is not a registry source. Set from the
    /// integration's ecosystem, never from <see cref="Type"/>.
    /// </summary>
    /// <remarks><c>required</c>: left unset, no source would reach a detector and the scan would report a clean
    /// "no new versions".</remarks>
    public required string Ecosystem { get; init; }

    /// <summary>The URL to scan. A pre-scan step may rewrite it.</summary>
    public required string Url { get; set; }

    public AuthCredential Credential { get; init; } = AuthCredential.None;

    /// <summary>Why the store could not resolve the credential, or empty; such a source counts as failed.</summary>
    public string CredentialError { get; init; } = string.Empty;

    /// <summary>Consecutive failed scans.</summary>
    public int FailureCount { get; set; }

    public ScanSourceStatus Status { get; set; } = ScanSourceStatus.Active;

    /// <summary>Error from the last scan; empty when it succeeded.</summary>
    public string LastScanError { get; set; } = string.Empty;

    public DateTime? LastScannedAt { get; set; }

    /// <summary>
    /// For a source a pre-scan step added, the source it was found under, whose credential it shares;
    /// <see cref="Guid.Empty"/> for a source the store loaded.
    /// </summary>
    public Guid DerivedFromSourceId { get; init; }

    /// <summary>
    /// What this source scans from instead of the integration's baseline, set by a pre-scan step;
    /// <see langword="null"/> shares the integration's.
    /// </summary>
    public SourceBaseline? Baseline { get; set; }

    /// <summary>The oldest version this enrichment source applies to; <see langword="null"/> for every version.</summary>
    public string? FirstVersion { get; init; }

    /// <summary>
    /// The version from which another repository applies instead; <see langword="null"/> when this source still does.
    /// </summary>
    public string? EndVersion { get; init; }

    /// <summary>
    /// What this source's detector remembers between scans (<see cref="ScanContext.DetectorState"/>).
    /// The pipeline replaces it only after the scan's versions commit.
    /// </summary>
    public string DetectorState { get; set; } = string.Empty;

    /// <summary>Records a scan this source answered. An unreachable source is active again.</summary>
    internal void RecordSuccess(DateTime scannedAt)
    {
        FailureCount = 0;
        LastScanError = string.Empty;
        LastScannedAt = scannedAt;

        if (Status == ScanSourceStatus.Unreachable)
            Status = ScanSourceStatus.Active;
    }

    /// <summary>Records a scan this source failed, with <paramref name="error"/> as <see cref="LastScanError"/>.</summary>
    /// <returns>Whether the source is now unreachable: it has failed five scans in a row.</returns>
    internal bool RecordFailure(string error, DateTime scannedAt)
    {
        FailureCount++;
        LastScanError = error;
        LastScannedAt = scannedAt;

        if (FailureCount < UnreachableAfterFailures)
            return false;

        Status = ScanSourceStatus.Unreachable;
        return true;
    }

    /// <summary>Keeps the state the detector returned. An empty state leaves the stored one.</summary>
    internal void KeepDetectorState(string state)
    {
        if (state.Length > 0)
            DetectorState = state;
    }
}
