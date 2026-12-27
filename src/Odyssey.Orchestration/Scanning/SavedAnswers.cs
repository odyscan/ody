using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Npm;
using Odyssey.NuGet;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>
/// The answers earlier scans of one integration saved, less than a week old and from the same sources and ody build,
/// so the scan asks only about the other versions. When the store fails, the scan goes on as if nothing were saved.
/// </summary>
/// <remarks>One per scan.</remarks>
internal sealed class SavedAnswers
{
    /// <summary>Notes can still change long after a release, so every answer is asked for again in the end.</summary>
    private static readonly TimeSpan KeptFor = TimeSpan.FromDays(7);

    /// <summary>Maintainers often add or fix notes in the days after a release, so its answers are not saved yet.</summary>
    private static readonly TimeSpan SettlesAfter = TimeSpan.FromDays(7);

    /// <summary>
    /// The version and the compiled code of every project that decides an answer. Debug builds of different code share
    /// one version.
    /// </summary>
    internal static readonly string OdyBuild = string.Join(' ',
    [
        typeof(SavedAnswers).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        .. new[] { typeof(SavedAnswers), typeof(VersionInfo), typeof(NuGetEcosystem), typeof(NpmEcosystem) }
            .Select(type => type.Module.ModuleVersionId.ToString("N")),
    ]);

    private readonly ISavedAnswerStore _store;
    private readonly Guid _integrationId;
    private readonly string _askedOf;
    private readonly DateTime _now;
    private readonly Dictionary<string, SavedAnswer> _byVersion;
    private readonly ILogger _logger;

    private SavedAnswers(
        ISavedAnswerStore store, ScanRequest request, DateTime now, Dictionary<string, SavedAnswer> byVersion, ILogger logger)
    {
        _store = store;
        _integrationId = request.IntegrationId;
        _askedOf = AskedOf(OdyBuild, request.Sources);
        _now = now;
        _byVersion = byVersion;
        _logger = logger;
    }

    /// <summary>Keeps nothing beyond the scan.</summary>
    public static SavedAnswers None(ILogger logger) =>
        new(new NoSavedAnswerStore(), new ScanRequest(Guid.Empty, string.Empty, string.Empty, null, []), DateTime.UnixEpoch, [], logger);

    public static async Task<SavedAnswers> LoadAsync(
        ISavedAnswerStore store, ScanRequest request, DateTime now, ILogger logger, CancellationToken cancellationToken)
    {
        var saved = new SavedAnswers(store, request, now, new(StringComparer.Ordinal), logger);
        await saved.LoadAsync(cancellationToken);
        return saved;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var (version, answer) in await _store.GetAsync(_integrationId, _askedOf, _now - KeptFor, cancellationToken))
                _byVersion[version] = answer;
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            _logger.LogWarning(
                ex, "The saved answers of integration {IntegrationId} could not be read; asking about every version.", _integrationId);
        }
    }

    /// <summary>The answer for <paramref name="version"/>, unless the registry now says something else about it.</summary>
    public SavedAnswer? Find(VersionInfo version) =>
        _byVersion.GetValueOrDefault(version.Version) is { } answer && answer.Listing == ListingOf(version) ? answer : null;

    /// <summary>Saves the answers that will still hold at the next scan.</summary>
    public async Task SaveAsync(
        IReadOnlyList<(VersionInfo Version, VersionAnswer Answer)> asked, CancellationToken cancellationToken)
    {
        List<SavedAnswer> settled =
        [
            .. asked
                .Where(a => IsSettled(a.Version, a.Answer))
                .Select(a => new SavedAnswer(a.Version.Version, ListingOf(a.Version), a.Answer.Notes, a.Answer.NoNotesReason) { UnreadNotesPage = a.Answer.UnreadNotesPage }),
        ];
        if (settled.Count == 0)
            return;

        foreach (var answer in settled)
            _byVersion[answer.Version] = answer;

        try
        {
            await _store.SaveAsync(_integrationId, _askedOf, _now, _now - KeptFor, settled, cancellationToken);
        }
        catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
        {
            _logger.LogWarning(
                ex, "The answers of integration {IntegrationId} could not be saved; the next scan asks again.", _integrationId);
        }
    }

    /// <summary>
    /// Whether every source was read in full, and the version is old enough for its notes to be final. One without a
    /// release date may be new, so it needs notes.
    /// </summary>
    private bool IsSettled(VersionInfo version, VersionAnswer answer) =>
        !answer.HasUnansweredSource
        && !answer.HasReadGap
        && (version.ReleasedAt is { } released ? released <= _now - SettlesAfter : answer.Notes.Count > 0);

    /// <summary>
    /// A hash of all that decides what a source answers, so an answer from before any of it changed is not used. Gaining
    /// a credential counts, since a private repository answers an anonymous request with nothing.
    /// </summary>
    internal static string AskedOf(string odyBuild, IReadOnlyList<ConfiguredSource> sources) =>
        HashOf(new
        {
            odyBuild,
            sources = sources.Select(s => new { s.Type, s.SafeUrl, s.PackageId, s.FirstVersion, s.EndVersion, s.Credential.IsAnonymous }),
        });

    /// <summary>
    /// The registry's date and metadata decide some answers: a release can be matched by date, and a NuGet deprecation
    /// can stand in for notes.
    /// </summary>
    private static string ListingOf(VersionInfo version) => HashOf(new { version.ReleasedAt, version.Metadata });

    private static string HashOf<T>(T value) =>
        Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
