namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// Extension point told which versions a scan has just recorded because a project runs them, before the
/// scan grades any report. A host that checks advisories before the scan checks these here, or this scan
/// would grade them as not checked.
/// </summary>
public interface IRunVersionsRecordedHook
{
    /// <summary>
    /// Called once the rows for <paramref name="versions"/> are committed. Must not throw except on
    /// cancellation: the hooks run in turn, and a throw ends the scan after its rows are stored.
    /// </summary>
    Task OnRecordedAsync(Guid integrationId, IReadOnlyList<string> versions, CancellationToken ct);
}
