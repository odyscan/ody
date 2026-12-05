using Odyssey.Abstractions.Advisories;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.Orchestration.Tests.Scanning;

internal sealed class RecordingReportWriter(ReportWriteResult? result = null) : IReportWriter
{
    public ReportWriteContext? LastContext { get; private set; }

    public int CallCount { get; private set; }

    public Task<ReportWriteResult> WriteReportsAsync(ReportWriteContext context, CancellationToken ct)
    {
        LastContext = context;
        CallCount++;
        return Task.FromResult(result ?? ReportWriteResult.None);
    }
}
