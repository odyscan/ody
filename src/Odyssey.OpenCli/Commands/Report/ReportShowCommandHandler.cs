using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Report;

/// <summary>
/// Runs <c>ody report show</c>. Suppressed reports are included, since the caller named the integration.
/// </summary>
internal sealed class ReportShowCommandHandler(
    ILogger<ReportShowCommandHandler> logger,
    OdysseyWorkspace workspace,
    ChangeReportStore changeReports)
{
    public async Task<int> RunAsync(
        DiscoveryFilter filter,
        OutputContext context,
        bool full,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(context);

        var steps = new CommandStep(logger, context, ReportShowCommand.CommandLabel);
        var rowsStep = await steps
            .TryReadAsync(workspace, changeReports.ListAsync, cancellationToken).ConfigureAwait(false);
        if (rowsStep.Failed(out var rowsExitCode))
        {
            return rowsExitCode;
        }

        var rows = rowsStep.Value;

        var reports = rows
            .Where(r => filter.Matches(r.Ecosystem, r.Identifier))
            .ToList();

        if (reports.Count == 0)
        {
            return steps.Fail(ExitCodes.NotFound, "no change report matches the given scope.");
        }

        if (context.Format == OutputFormat.Json)
        {
            ReportEnvelopeJsonWriter.Write(
                context.Out, ReportShowCommand.CommandLabel, workspace.RepositoryRoot, reports, context.Pretty,
                full ? ReportBody.Markdown : ReportBody.Digest, includeSummary: false);
        }
        else
        {
            for (var index = 0; index < reports.Count; index++)
            {
                if (index > 0)
                {
                    context.Out.Write('\n');
                }
                context.Out.Write(context.RenderMarkdown(full ? reports[index].ToMarkdown() : reports[index].ToDigestMarkdown(context.WorkspaceCommand("report show --full"))));
            }
            context.Out.Flush();
        }

        return ExitCodes.Success;
    }
}
