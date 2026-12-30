using Odyssey.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Discovery.Tracking;

namespace Odyssey.OpenCli.Commands.Discover;

internal static class StoredSpellingExtensions
{
    extension(IReadOnlyList<ConsolidatedIntegration> discovered)
    {
        /// <summary>
        /// Names each package as <paramref name="stored"/> spells it, so it keeps its row when the code changes the
        /// letter case. Of several stored spellings a tracked one wins, so the package stays in the scans.
        /// </summary>
        public IReadOnlyList<ConsolidatedIntegration> InStoredSpelling(
            IReadOnlyList<PersistedIntegration> stored, Ecosystems ecosystems)
        {
            var storedByName = stored.ToLookup(s => s.Identifier, StringComparer.OrdinalIgnoreCase);
            return
            [
                .. discovered.Select(found => storedByName[found.Identifier]
                    .Where(s => s.Ecosystem == found.Ecosystem
                        && ecosystems.IdentifierComparer(found.Ecosystem).Equals(s.Identifier, found.Identifier))
                    .OrderByDescending(s => s.IsTracked)
                    .ThenByDescending(s => s.Identifier == found.Identifier)
                    .FirstOrDefault() is { } match
                        ? found with { Identifier = match.Identifier }
                        : found),
            ];
        }
    }
}
