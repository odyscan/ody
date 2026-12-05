using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.ConsoleUi.Discovery;

public static class DiscoveryFilterExtensions
{
    extension(DiscoveryFilter filter)
    {
        /// <summary>
        /// Returns <c>true</c> when every <c>--ecosystem</c> is a known key, so a typo such as <c>pipy</c>
        /// fails instead of matching nothing. Otherwise logs a warning, writes an error that starts with
        /// <paramref name="command"/> (e.g. <c>ody discover</c>) and returns <c>false</c>.
        /// </summary>
        public bool ValidateEcosystems(
            IEnumerable<IEcosystemDiscoverer> discoverers,
            ILogger logger,
            TextWriter error,
            string command)
        {
            ArgumentNullException.ThrowIfNull(error);

            if (filter.ValidateEcosystems(discoverers, logger, command, out var problem))
            {
                return true;
            }

            error.WriteLine($"{command}: {problem}");
            return false;
        }

        /// <summary>
        /// Checks the ecosystems as above; on an unknown one returns <c>false</c> with the error in
        /// <paramref name="problem"/>.
        /// </summary>
        public bool ValidateEcosystems(
            IEnumerable<IEcosystemDiscoverer> discoverers,
            ILogger logger,
            string command,
            out string problem)
        {
            ArgumentNullException.ThrowIfNull(discoverers);
            ArgumentNullException.ThrowIfNull(logger);

            problem = string.Empty;
            var known = discoverers
                .Select(d => d.Ecosystem)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var unknown = filter.Ecosystems
                .Where(e => !known.Contains(e))
                .ToList();
            if (unknown.Count == 0)
                return true;

            var valid = string.Join(", ", known.OrderBy(k => k, StringComparer.Ordinal));
            logger.LogWarning(
                "{Command} rejected unknown ecosystem(s) {Unknown}; valid ecosystems are {Valid}.",
                command, string.Join(", ", unknown), valid);
            problem = $"unknown ecosystem(s): {string.Join(", ", unknown)}. Valid ecosystems: {valid}.";
            return false;
        }
    }
}
