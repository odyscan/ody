using System.Runtime.CompilerServices;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

internal static class ScanStoreExtensions
{
    /// <summary>Keeps each lookup well under SQLite's bound-variable limit on a package with a long history.</summary>
    private const int StoredLookupBatchSize = 500;

    extension(IScanStore store)
    {
        /// <summary>
        /// The stored rows for <paramref name="versions"/>, a batch at a time, paired with the batch that
        /// produced them.
        /// </summary>
        /// <remarks>Streamed, so a package with thousands of versions holds one batch of metadata bags at a time.</remarks>
        public async IAsyncEnumerable<(string[] Batch, IReadOnlyDictionary<string, StoredVersionMetadata> Stored)>
            StoredInBatchesAsync(
                Guid integrationId,
                IReadOnlyList<string> versions,
                [EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var batch in versions.Chunk(StoredLookupBatchSize))
                yield return (batch, await store.GetVersionMetadataAsync(integrationId, batch, ct));
        }
    }
}
