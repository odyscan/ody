using Odyssey.Orchestration.Scanning;

namespace Odyssey.Tests.Common.Orchestration;

public sealed class InMemorySavedAnswerStore : ISavedAnswerStore
{
    private readonly Dictionary<(Guid Integration, string Version), (string AskedOf, DateTime SavedAt, SavedAnswer Answer)> _saved = [];

    public bool FailsToRead { get; set; }

    public bool FailsToSave { get; set; }

    public string LastAskedOf { get; private set; } = string.Empty;

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, SavedAnswer>> GetAsync(
        Guid integrationId, string askedOf, DateTime savedSince, CancellationToken cancellationToken) =>
        FailsToRead
            ? throw new InvalidOperationException("database is locked")
            : Task.FromResult<IReadOnlyDictionary<string, SavedAnswer>>(_saved
                .Where(s => s.Key.Integration == integrationId && s.Value.AskedOf == askedOf && s.Value.SavedAt > savedSince)
                .ToDictionary(s => s.Key.Version, s => s.Value.Answer));

    /// <inheritdoc />
    public Task SaveAsync(
        Guid integrationId,
        string askedOf,
        DateTime savedAt,
        DateTime dropUntil,
        IReadOnlyList<SavedAnswer> answers,
        CancellationToken cancellationToken)
    {
        if (FailsToSave)
            throw new InvalidOperationException("database is locked");

        LastAskedOf = askedOf;
        foreach (var answer in answers)
            _saved[(integrationId, answer.Version)] = (askedOf, savedAt, answer);
        return Task.CompletedTask;
    }
}
