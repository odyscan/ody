namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>The reviewed integrations of one ecosystem, with counts taken from <see cref="Rows"/>.</summary>
/// <param name="Ecosystem">The key the rows share, such as <c>nuget</c>; the review orders its groups by it.</param>
/// <param name="Rows">The integrations in the ecosystem, present and removed alike.</param>
public sealed record EcosystemGroup(string Ecosystem, IReadOnlyList<ReviewRow> Rows)
{
    private readonly Tally _tally = Tally.Of(Rows);

    /// <summary>Integrations found in code this run: every row not <see cref="ReviewState.Removed"/>.</summary>
    public int Found => _tally.Found;

    public int New => _tally.New;

    public int Updated => _tally.Updated;

    public int Removed => _tally.Removed;

    /// <summary>Tracked integrations among those found.</summary>
    public int Tracked => _tally.Tracked;

    private readonly record struct Tally(int Found, int New, int Updated, int Removed, int Tracked)
    {
        public static Tally Of(IReadOnlyList<ReviewRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);

            int found = 0, @new = 0, updated = 0, removed = 0, tracked = 0;
            foreach (var row in rows)
            {
                if (row.State == ReviewState.Removed)
                {
                    removed++;
                    continue;
                }

                switch (row.State)
                {
                    case ReviewState.New: @new++; break;
                    case ReviewState.Updated: updated++; break;
                }

                found++;
                if (row.IsTracked)
                    tracked++;
            }

            return new Tally(found, @new, updated, removed, tracked);
        }
    }
}
