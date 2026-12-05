using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Writes a scan's change reports, called once per scan after any transitions are saved.</summary>
public interface IReportWriter
{
    /// <summary>
    /// Returns what was written or suppressed. With <see cref="ReportWriteContext.HasTransitions"/>, it reports
    /// the update to the new versions. Without, which is most scans, it grades only the version each project
    /// runs, for an advisory affecting it or a standing no longer <see cref="RegistryStanding.Offered"/>.
    /// </summary>
    Task<ReportWriteResult> WriteReportsAsync(ReportWriteContext context, CancellationToken ct);
}
