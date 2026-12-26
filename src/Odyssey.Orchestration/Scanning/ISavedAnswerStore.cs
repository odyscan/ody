namespace Odyssey.Orchestration.Scanning;

/// <summary>Keeps what a scan's sources answered about each version, so the next scan need not ask again.</summary>
/// <remarks>
/// For a host whose scans list the same versions every time. Register it as a singleton: the scanner is one, and scans
/// of several integrations call it at once. Times are UTC. A failure is logged and the scan goes on without it. A reused
/// answer leaves its source out of <see cref="Models.ScanResult.SourceOutcomes"/>, since the source was not asked.
/// </remarks>
public interface ISavedAnswerStore
{
    /// <summary>
    /// The integration's answers saved after <paramref name="savedSince"/>, by version. <paramref name="askedOf"/> stands
    /// for the sources asked: answers saved under another value are left out.
    /// </summary>
    Task<IReadOnlyDictionary<string, SavedAnswer>> GetAsync(
        Guid integrationId, string askedOf, DateTime savedSince, CancellationToken cancellationToken);

    /// <summary>
    /// Saves <paramref name="answers"/> in place of any the integration has for the same versions, and deletes its
    /// answers saved by <paramref name="dropUntil"/> or under another <paramref name="askedOf"/>, which no scan will use.
    /// </summary>
    Task SaveAsync(
        Guid integrationId,
        string askedOf,
        DateTime savedAt,
        DateTime dropUntil,
        IReadOnlyList<SavedAnswer> answers,
        CancellationToken cancellationToken);
}
