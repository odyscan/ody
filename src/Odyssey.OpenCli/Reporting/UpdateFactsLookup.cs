using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.OpenCli.Reporting;

/// <summary>Looks up what the registry and the repository say about an update beyond its versions' own notes.</summary>
internal sealed class UpdateFactsLookup(
    MigrationGuideLookup migrationGuides,
    ICompareLinkFinder compareLinks,
    PublicApiLookup publicApi,
    PrereleaseNotesLookup prereleaseNotes)
{
    /// <summary>The facts for <paramref name="plan"/>; offline, only kept ones, with the rest marked for a later scan.</summary>
    public async Task<UpdateFacts> ForAsync(UpdateReportPlan plan, ReportWriteContext context, CancellationToken ct)
    {
        var online = context.CheckAdvisories;
        var guides = await migrationGuides
            .ForAsync(plan.Inputs.Entry, plan.FromVersion, plan.Deltas, online, ct)
            .ConfigureAwait(false);
        var compareLink = !plan.HasBaseline ? CompareLink.None
            : !online ? CompareLink.NotLookedUp
            : await compareLinks.FindAsync(context.Sources, plan.FromVersion, plan.ToVersion, ct).ConfigureAwait(false);
        var api = await publicApi
            .ForAsync(plan.Inputs.Entry, context, plan.FromVersion, plan.ToVersion, ct)
            .ConfigureAwait(false);
        var prereleases = await prereleaseNotes.ForAsync(plan.NotesRequest(), context, ct).ConfigureAwait(false);

        var hasUnreadNotes = !online
            || prereleases.CouldNotLook
            || guides.CouldNotLook
            || plan.Deltas.Any(d => d.HasUnansweredSource);
        return new UpdateFacts(guides, compareLink, api, prereleases,
            (hasUnreadNotes ? UnreadFacts.NotesOrGuides : UnreadFacts.None)
            | (compareLink.CouldNotLook ? UnreadFacts.CompareLink : UnreadFacts.None)
            | (api.MayRetry ? UnreadFacts.PublicApi : UnreadFacts.None));
    }
}
