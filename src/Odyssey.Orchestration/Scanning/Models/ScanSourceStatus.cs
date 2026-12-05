namespace Odyssey.Orchestration.Scanning.Models;

public enum ScanSourceStatus
{
    Active,

    /// <summary>Failed too many scans in a row.</summary>
    Unreachable,

    Paused
}
