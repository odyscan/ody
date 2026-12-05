using Odyssey.Reporting.Models;

namespace Odyssey.Reporting.Generators;

/// <summary>Builds a change report from the changelogs of the versions an upgrade crosses.</summary>
public interface IReportGenerator
{
    Task<ChangeReportResult> GenerateAsync(ReportRequest request, CancellationToken cancellationToken);
}
