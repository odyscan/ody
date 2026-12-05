
namespace Odyssey.OpenCli.Store;

internal sealed partial class LocalScanStore
{
    private const byte RegistrySourceIdMarker = 0x01;
    private const byte EnrichmentSourceIdMarker = 0x02;
    private const byte SentinelVersionIdMarker = 0x80;

    /// <summary>The registry source's id, the same on every scan so telemetry can match the source.</summary>
    internal static Guid DeriveSourceId(Guid integrationId) =>
        DeriveId(integrationId, static bytes => bytes[0] ^= RegistrySourceIdMarker);

    /// <summary>
    /// The enrichment source's id, one per URL since the pipeline keys source state by id. It is the same on every
    /// run, because FNV-1a, unlike <see cref="string.GetHashCode()"/>, is not seeded per process.
    /// </summary>
    internal static Guid DeriveEnrichmentSourceId(Guid integrationId, string url)
    {
        var hash = Fnv1a(url);
        return DeriveId(integrationId, bytes =>
        {
            for (var i = 0; i < 8; i++)
            {
                bytes[8 + i] ^= (byte)(hash >> (i * 8));
            }
            bytes[0] ^= EnrichmentSourceIdMarker;
        });
    }

    /// <summary>The latest-known sentinel's id, the same on every scan so the next first transition dedupes.</summary>
    internal static Guid DeriveSentinelLatestKnownVersionId(Guid integrationId) =>
        DeriveId(integrationId, static bytes => bytes[15] ^= SentinelVersionIdMarker);

    private delegate void GuidByteMutator(Span<byte> bytes);

    private static Guid DeriveId(Guid source, GuidByteMutator mutate)
    {
        var bytes = source.ToByteArray();
        mutate(bytes);
        return new Guid(bytes);
    }

    private static ulong Fnv1a(string value)
    {
        const ulong offset = 14695981039346656037;
        const ulong prime = 1099511628211;
        var hash = offset;
        foreach (var c in value)
        {
            hash ^= c;
            hash *= prime;
        }
        return hash;
    }
}
