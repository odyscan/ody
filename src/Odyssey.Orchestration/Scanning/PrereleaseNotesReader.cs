using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <inheritdoc />
internal sealed class PrereleaseNotesReader(
    VersionSourceFactory sourceFactory, TimeProvider clock, ILogger<PrereleaseNotesReader> logger) : IPrereleaseNotesReader
{
    /// <summary>
    /// How many prereleases in a row may have no notes of their own before the rest of their line is left out. Nightly builds have
    /// none, and each lookup can cost two GitHub requests, of the 60 an hour a scan without a token gets.
    /// </summary>
    private const int MaxMissesInARow = 5;

    /// <inheritdoc />
    public async Task<IReadOnlyList<VersionDelta>> ReadAsync(
        IReadOnlyList<ConfiguredSource> sources,
        IReadOnlyList<IReadOnlyList<VersionDelta>> lines,
        CancellationToken cancellationToken)
    {
        var (detectorSources, enricherSources) = sourceFactory.SeparateSources(sources);
        var run = EnrichmentRun.For(sourceFactory, enricherSources, detectorSources, SavedAnswers.None(logger), clock, logger);

        var read = new List<VersionDelta>();
        foreach (var line in lines)
        {
            read.AddRange(await ReadLineAsync(run, line, cancellationToken));
        }

        return read;
    }

    private static async Task<List<VersionDelta>> ReadLineAsync(
        EnrichmentRun run, IReadOnlyList<VersionDelta> line, CancellationToken cancellationToken)
    {
        var read = new List<VersionDelta>();
        var missesInARow = 0;
        foreach (var prerelease in line.Reverse())
        {
            var found = await ReadOneAsync(run, prerelease, cancellationToken);
            read.Add(found);
            missesInARow = found.Enrichments.OwnNotes().Count == 0 ? missesInARow + 1 : 0;
            if (missesInARow == MaxMissesInARow)
            {
                break;
            }
        }

        return read;
    }

    private static async Task<VersionDelta> ReadOneAsync(
        EnrichmentRun run, VersionDelta prerelease, CancellationToken cancellationToken)
    {
        var version = prerelease.VersionString;
        DateTime? releasedAt = prerelease.ReleaseDate == DateTime.MinValue ? null : prerelease.ReleaseDate;
        var result = await run.EnrichAsync(
            [version],
            ReadOnlyDictionary<string, DateTime?>.Empty,
            new Dictionary<string, VersionInfo> { [version] = new(version, releasedAt) },
            tracksPrerelease: true,
            cancellationToken);
        return result.Deltas.Single();
    }
}
