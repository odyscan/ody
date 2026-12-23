using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>Looks up the notes of prereleases, which a scan records without notes when no project tracks them.</summary>
public interface IPrereleaseNotesReader
{
    /// <summary>
    /// The prereleases asked about, each with the notes <paramref name="sources"/> give it. Each of
    /// <paramref name="lines"/> is one release line, oldest first; its older prereleases are left out when the newer
    /// ones have no notes. A failed source is marked (<see cref="VersionDelta.HasUnansweredSource"/>), never thrown.
    /// </summary>
    Task<IReadOnlyList<VersionDelta>> ReadAsync(
        IReadOnlyList<ConfiguredSource> sources,
        IReadOnlyList<IReadOnlyList<VersionDelta>> lines,
        CancellationToken cancellationToken);
}
