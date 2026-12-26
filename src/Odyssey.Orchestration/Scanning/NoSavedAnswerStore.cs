namespace Odyssey.Orchestration.Scanning;

/// <summary>Keeps nothing, so every scan asks about every version it lists.</summary>
internal sealed class NoSavedAnswerStore : ISavedAnswerStore
{
    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, SavedAnswer>> GetAsync(
        Guid integrationId, string askedOf, DateTime savedSince, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, SavedAnswer>>(new Dictionary<string, SavedAnswer>());

    /// <inheritdoc />
    public Task SaveAsync(
        Guid integrationId,
        string askedOf,
        DateTime savedAt,
        DateTime dropUntil,
        IReadOnlyList<SavedAnswer> answers,
        CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
