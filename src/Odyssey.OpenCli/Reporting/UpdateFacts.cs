using Odyssey.Abstractions.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.MigrationGuides;

namespace Odyssey.OpenCli.Reporting;

/// <summary>What was looked up for an update beyond its versions' own notes.</summary>
/// <param name="MigrationGuides">The maintainers' guides for the majors the update crosses.</param>
/// <param name="CompareLink">The GitHub page that compares the update's two versions.</param>
/// <param name="PublicApi">What the update removes from the package's public API.</param>
/// <param name="Prereleases">The notes of the prereleases that led to the update's versions.</param>
/// <param name="Unread">What this scan could not read, so a later one tries it again.</param>
internal sealed record UpdateFacts(
    MigrationGuideAnswer MigrationGuides,
    CompareLink CompareLink,
    PublicApiComparison PublicApi,
    PrereleaseNotesAnswer Prereleases,
    UnreadFacts Unread);
