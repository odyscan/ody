using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Reporting;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

public static class PublicApiComparerExtensions
{
    extension(IPublicApiComparer comparer)
    {
        /// <summary>
        /// The answer of the first registry among <paramref name="sources"/> that serves both versions, or null when
        /// none does. A registry that fails is logged at <paramref name="failureLevel"/>, as only the host knows whether
        /// its user sees the failure, and the next one is asked. Each gets only its own credential.
        /// </summary>
        public async Task<PublicApiComparison?> FirstAnswerAsync(
            IEnumerable<ConfiguredSource> sources,
            string fromVersion,
            string toVersion,
            ILogger logger,
            LogLevel failureLevel,
            CancellationToken cancellationToken)
        {
            foreach (var registry in sources.Where(source => source.IsRegistrySource))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (await comparer
                        .CompareAsync(registry.ToDetectorDescriptor(), fromVersion, toVersion, cancellationToken)
                        .ConfigureAwait(false) is { } found)
                    {
                        return found;
                    }
                }
                catch (Exception ex) when (ex.IsFailureNotCancellation(cancellationToken))
                {
                    logger.Log(failureLevel, ex, "Could not compare the public API of {PackageId} {FromVersion} and {ToVersion}.",
                        registry.PackageId, fromVersion, toVersion);
                }
            }

            return null;
        }
    }
}
