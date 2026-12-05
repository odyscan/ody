using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Discovery;
using Odyssey.OpenCli.Commands.Report;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Commands.Handoff;

/// <summary>
/// Runs <c>ody handoff</c>: writes the reports in scope, most urgent first, leaving out suppressed ones
/// unless <c>--all</c>. An empty scope is not an error.
/// </summary>
internal sealed class HandoffCommandHandler(
    ILogger<HandoffCommandHandler> logger,
    OdysseyWorkspace workspace,
    ChangeReportStore changeReports)
{
    public async Task<int> RunAsync(
        DiscoveryFilter filter,
        bool includeSuppressed,
        OutputContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(context);

        var rowsStep = await new CommandStep(logger, context, HandoffCommand.CommandLabel)
            .TryReadAsync(workspace, changeReports.ListAsync, cancellationToken).ConfigureAwait(false);
        if (rowsStep.Failed(out var rowsExitCode))
        {
            return rowsExitCode;
        }

        var rows = rowsStep.Value;

        var reports = rows
            .Where(r => filter.Matches(r.Ecosystem, r.Identifier))
            .Where(r => includeSuppressed || !r.IsSuppressed)
            .OrderByDescending(AdvisoryUrgency)
            .ThenByDescending(r => r.Content.Report.Severity)
            .ThenBy(r => r.Ecosystem, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Identifier, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var document = HandoffDocument.Render(reports, filter, DateTime.UtcNow);

        if (context.Format == OutputFormat.Json)
        {
            var envelope = ReportEnvelopeJsonWriter.Build(
                HandoffCommand.CommandLabel, workspace.RepositoryRoot, reports,
                includeMarkdown: true, includeSummary: true);
            envelope["document"] = document;
            ReportEnvelopeJsonWriter.Write(context.Out, envelope, context.Pretty);
        }
        else
        {
            context.Out.Write(document);
            context.Out.Flush();
        }

        return ExitCodes.Success;
    }

    private static int AdvisoryUrgency(ChangeReportRecord report) =>
        report.Content.SecurityAdvisories.Count == 0 ? 0 : report.Content.SecurityAdvisories.Max(BandRank);

    private static int BandRank(SecurityAdvisory advisory) =>
        CvssSeverity.NormalizeBand(advisory.Severity) switch
        {
            "Critical" => 5,
            "High" => 4,
            "Medium" => 3,
            "Low" => 2,
            _ => 1,
        };
}
