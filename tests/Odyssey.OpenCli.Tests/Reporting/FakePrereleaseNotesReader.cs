using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>Gives each prerelease the notes set for it, and records what it was asked.</summary>
internal sealed class FakePrereleaseNotesReader : IPrereleaseNotesReader
{
    public Dictionary<string, VersionEnrichment> Notes { get; } = [];

    /// <summary>Versions a source could not be asked about.</summary>
    public HashSet<string> Unanswered { get; } = [];

    public List<string> Asked { get; } = [];

    public IReadOnlyList<ConfiguredSource> Sources { get; private set; } = [];

    public Task<IReadOnlyList<VersionDelta>> ReadAsync(
        IReadOnlyList<ConfiguredSource> sources,
        IReadOnlyList<IReadOnlyList<VersionDelta>> lines,
        CancellationToken cancellationToken)
    {
        var prereleases = lines.SelectMany(line => line).ToList();
        Sources = sources;
        Asked.AddRange(prereleases.Select(p => p.VersionString));
        return Task.FromResult<IReadOnlyList<VersionDelta>>(
        [
            .. prereleases.Select(p => p with
            {
                Enrichments = Notes.TryGetValue(p.VersionString, out var notes) ? [notes] : [],
                HasUnansweredSource = Unanswered.Contains(p.VersionString),
            }),
        ]);
    }
}
