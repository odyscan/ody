using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Reporting;

/// <summary>
/// The prerelease notes found for an update, by the stable version they led to. <paramref name="CouldNotLook"/> is
/// true when some may exist that could not be read.
/// </summary>
internal sealed record PrereleaseNotesAnswer(
    IReadOnlyDictionary<string, IReadOnlyList<PrereleaseNotes>> ByStableVersion, bool CouldNotLook)
{
    public static readonly PrereleaseNotesAnswer None =
        new(new Dictionary<string, IReadOnlyList<PrereleaseNotes>>(), CouldNotLook: false);

    public static readonly PrereleaseNotesAnswer NotLookedUp = None with { CouldNotLook = true };
}
