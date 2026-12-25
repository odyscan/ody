using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>Plans an update report: grades it, then looks up what the registry and the repository say beyond the notes.</summary>
internal sealed class UpdateReportPlanner(
    MigrationGuideLookup migrationGuides, ICompareLinkFinder compareLinks, PublicApiLookup publicApi)
{
    public async Task<UpdateReportPlan> PlanAsync(
        ReportInputs inputs, ReportWriteContext context, IReadOnlyList<VersionDelta> deltas, CancellationToken ct)
    {
        var plan = UpdateReportPlan.For(inputs, context.LatestKnownVersion, deltas);
        var guides = await migrationGuides
            .ForAsync(inputs.Entry, plan.FromVersion, plan.Deltas, online: context.CheckAdvisories, ct)
            .ConfigureAwait(false);
        var compareLink = !plan.HasBaseline ? CompareLink.None
            : !context.CheckAdvisories ? CompareLink.NotLookedUp
            : await compareLinks.FindAsync(context.Sources, plan.FromVersion, plan.ToVersion, ct).ConfigureAwait(false);
        var api = await publicApi.ForAsync(inputs.Entry, context, plan.FromVersion, plan.ToVersion, ct).ConfigureAwait(false);
        return plan with { MigrationGuides = guides, CompareLink = compareLink, PublicApi = api };
    }
}
