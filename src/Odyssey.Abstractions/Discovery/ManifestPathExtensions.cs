namespace Odyssey.Abstractions.Discovery;

public static class ManifestPathExtensions
{
    extension(IEnumerable<string> manifestPaths)
    {
        /// <summary>
        /// The distinct manifest paths in ordinal order. Ordinal matches the case-sensitive key the store uses.
        /// </summary>
        public IReadOnlyList<string> DistinctOrdered()
        {
            ArgumentNullException.ThrowIfNull(manifestPaths);

            return manifestPaths
                .Distinct(StringComparer.Ordinal)
                .OrderBy(m => m, StringComparer.Ordinal)
                .ToList();
        }
    }
}
