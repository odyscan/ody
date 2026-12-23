using Microsoft.Extensions.Logging;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>Runs <c>ody report list</c>; suppressed reports are included only with <c>--all</c>.</summary>
internal sealed class ReportListCommandHandler(
    ILogger<ReportListCommandHandler> logger,
    OdysseyWorkspace workspace,
    ChangeReportStore changeReports,
    TimeProvider time)
{
    public async Task<int> RunAsync(
        bool includeSuppressed,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var rowsStep = await new CommandStep(logger, context, ReportListCommand.CommandLabel)
            .TryReadAsync(workspace, changeReports.ListAsync, cancellationToken).ConfigureAwait(false);
        if (rowsStep.Failed(out var rowsExitCode))
        {
            return rowsExitCode;
        }

        var rows = rowsStep.Value;

        var reports = rows
            .Where(r => includeSuppressed || !r.IsSuppressed)
            .OrderByDescending(r => r.Content.Report.Severity)
            .ThenByDescending(r => r.GeneratedAt)
            .ThenBy(r => r.Package, StringComparer.Ordinal)
            .ToList();

        if (context.Format == OutputFormat.Json)
        {
            ReportEnvelopeJsonWriter.Write(
                context.Out, ReportListCommand.CommandLabel, workspace.RepositoryRoot, reports, context.Pretty,
                ReportBody.None, includeSummary: true);
        }
        else
        {
            ReportListTextWriter.Write(context, workspace.RepositoryRoot, reports, withStatus: includeSuppressed, time.GetUtcNow().UtcDateTime);
        }

        return ExitCodes.Success;
    }
}
