namespace Odyssey.Abstractions;

public static class EcosystemKeyedExtensions
{
    extension<T>(IEnumerable<T> parts) where T : IEcosystemKeyed
    {
        /// <summary>The parts keyed by ecosystem, ignoring case.</summary>
        /// <exception cref="InvalidOperationException">Two parts claim one ecosystem.</exception>
        public IReadOnlyDictionary<string, T> ByEcosystem()
        {
            var byEcosystem = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in parts)
            {
                if (!byEcosystem.TryAdd(part.Ecosystem, part))
                {
                    var first = byEcosystem[part.Ecosystem];
                    throw new InvalidOperationException(
                        $"Two {typeof(T).Name} parts are registered for ecosystem '{first.Ecosystem}': " +
                        $"{first.GetType().Name} and {part.GetType().Name}.");
                }
            }

            return byEcosystem;
        }
    }
}
