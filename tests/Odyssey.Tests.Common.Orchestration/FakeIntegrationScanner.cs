using System.Collections.Concurrent;
using Odyssey.Abstractions.Scanner;
using Odyssey.Abstractions.Versioning;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>
/// Controls what a scan finds, for every integration or for one named integration, and records each request.
/// A per-integration answer wins over the default.
/// </summary>
public sealed class FakeIntegrationScanner : IIntegrationScanner
{
    private readonly Dictionary<Guid, ScanAnswer> _answersByIntegration = [];
    private readonly ConcurrentQueue<ScanRequest> _calls = new();
    private readonly ScanAnswer _default;

    private bool _respectsVersionFloor;
    private bool _enumerated;
    private IReadOnlyList<VersionInfo> _candidates = [];
    private IReadOnlyList<VersionDelta> _backports = [];
    private readonly Dictionary<Guid, Exception> _detectorFailures = [];
    private readonly Dictionary<string, IReadOnlyList<VersionEnrichment>> _recovered = [];
    private readonly Dictionary<Guid, string> _detectorStates = [];
    private Exception? _everyDetectorFailure;
    private Exception? _everyEnricherFailure;
    private IReadOnlyList<ParkedSource> _parked = [];

    /// <summary>A scanner that finds nothing for every integration.</summary>
    public FakeIntegrationScanner() : this(ScanAnswer.Nothing)
    {
    }

    private FakeIntegrationScanner(ScanAnswer @default) => _default = @default;

    /// <summary>Awaited at the start of each scan, so a test can hold one while others run.</summary>
    public Func<ScanRequest, Task> OnScan { get; set; } = _ => Task.CompletedTask;

    public IReadOnlyList<ScanRequest> Calls => [.. _calls];

    public ScanRequest? LastRequest => _calls.LastOrDefault();

    public static FakeIntegrationScanner Returning(params VersionDelta[] versions) =>
        new(new ScanAnswer(versions, null));

    public static FakeIntegrationScanner Throwing(Exception exception) =>
        new(new ScanAnswer([], exception));

    public FakeIntegrationScanner WithVersions(Guid integrationId, params VersionDelta[] versions)
    {
        _answersByIntegration[integrationId] = new ScanAnswer(versions, null);
        return this;
    }

    public FakeIntegrationScanner FailWith(Guid integrationId, Exception exception)
    {
        _answersByIntegration[integrationId] = new ScanAnswer([], exception);
        return this;
    }

    /// <summary>
    /// Returns only versions newer than the request's <see cref="ScanRequest.AfterVersion"/>, as a real feed
    /// detector does. Without it a re-scan still reports the same versions.
    /// </summary>
    public FakeIntegrationScanner RespectingTheVersionFloor()
    {
        _respectsVersionFloor = true;
        return this;
    }

    /// <summary>
    /// Returns these as restatement candidates: versions at or below the floor that the detector's fetch also
    /// covered. <see cref="RespectingTheVersionFloor"/> does not filter them.
    /// </summary>
    public FakeIntegrationScanner WithRestatementCandidates(params VersionInfo[] candidates)
    {
        _candidates = candidates;
        return this;
    }

    public FakeIntegrationScanner WithBackports(params VersionDelta[] backports)
    {
        _backports = backports;
        return this;
    }

    /// <summary>
    /// Reports the scan's versions as the registry's full list, so the pipeline may conclude that a version it
    /// holds and the scan did not name was removed. Off by default, so a fake does not speak for a source.
    /// </summary>
    public FakeIntegrationScanner Enumerating()
    {
        _enumerated = true;
        return this;
    }

    /// <summary>
    /// Reports that one source's detector failed. The scan still succeeds, as the real scanner's does, and every
    /// other registry source reports as answered.
    /// </summary>
    public FakeIntegrationScanner WithDetectorFailure(Guid sourceId, Exception exception)
    {
        _detectorFailures[sourceId] = exception;
        return this;
    }

    /// <summary>
    /// What the enrichers give <paramref name="version"/>, returned only when the request lists it as awaiting
    /// notes, as the real scanner does.
    /// </summary>
    public FakeIntegrationScanner WithRecoveredEnrichments(string version, params VersionEnrichment[] enrichments)
    {
        _recovered[version] = enrichments;
        return this;
    }

    public FakeIntegrationScanner FailingEveryDetector(Exception exception)
    {
        _everyDetectorFailure = exception;
        return this;
    }

    public FakeIntegrationScanner FailingEveryEnricher(Exception exception)
    {
        _everyEnricherFailure = exception;
        return this;
    }

    public FakeIntegrationScanner WithParked(params ParkedSource[] parked)
    {
        _parked = parked;
        return this;
    }

    public FakeIntegrationScanner WithDetectorState(Guid sourceId, string state)
    {
        _detectorStates[sourceId] = state;
        return this;
    }

    public async Task<ScanResult> ScanAsync(ScanRequest request, CancellationToken cancellationToken = default)
    {
        _calls.Enqueue(request);
        await OnScan(request);
        cancellationToken.ThrowIfCancellationRequested();

        var answer = _answersByIntegration.GetValueOrDefault(request.IntegrationId, _default);

        return answer.Failure is null
            ? new ScanResult(
                AboveFloor(answer.Versions, request.AfterVersion), _candidates, _enumerated, Outcomes(request))
            {
                RecoveredEnrichments = request.VersionsAwaitingNotes.Keys
                    .Where(_recovered.ContainsKey)
                    .ToDictionary(v => v, v => _recovered[v]),
                DetectorStates = _detectorStates,
                Parked = _parked,
                Backports = _backports,
            }
            : throw answer.Failure;
    }

    /// <summary>
    /// Every registry source, since each runs a detector; an enrichment source only once its enricher is told to fail.
    /// </summary>
    private Dictionary<Guid, Exception?> Outcomes(ScanRequest request) =>
        request.Sources
            .Where(source => source.SourceId is not null && (source.IsRegistrySource || _everyEnricherFailure is not null))
            .ToDictionary(source => source.SourceId!.Value, source => source.IsRegistrySource
                ? _detectorFailures.GetValueOrDefault(source.SourceId!.Value) ?? _everyDetectorFailure
                : _everyEnricherFailure);

    private IReadOnlyList<VersionDelta> AboveFloor(IReadOnlyList<VersionDelta> versions, string? afterVersion) =>
        !_respectsVersionFloor || string.IsNullOrEmpty(afterVersion)
            ? versions
            : [.. versions.Where(version => VersionNormalizer.IsNewerThan(version.VersionString, afterVersion))];

    private sealed record ScanAnswer(IReadOnlyList<VersionDelta> Versions, Exception? Failure)
    {
        public static readonly ScanAnswer Nothing = new([], null);
    }
}
