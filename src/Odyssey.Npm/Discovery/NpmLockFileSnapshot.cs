using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Npm.Discovery;

/// <summary>
/// Shared by the npm lock file discoverers. Every row carries the lock file type, so the ecosystem
/// discoverer can tell the repository's package manager.
/// </summary>
internal static class NpmLockFileSnapshot
{
    /// <summary>
    /// Runs <paramref name="parse"/> on a lock file, stamping every row with <paramref name="lockFileType"/>.
    /// A parse failure is logged; the rows added before it are kept. <paramref name="parse"/> adds the file's rows
    /// to the list, each carrying the given metadata bag.
    /// </summary>
    public static DiscoveryResult Discover(
        string fileContent,
        string filePath,
        string lockFileType,
        ILogger logger,
        Action<string, JsonObject, List<DiscoveredIntegration>> parse)
    {
        var metadata = NpmOccurrenceMetadata.LockFileType(lockFileType);
        var rows = new List<DiscoveredIntegration>();
        var parseFailed = false;

        if (!string.IsNullOrWhiteSpace(fileContent))
        {
            try
            {
                parse(fileContent, metadata, rows);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Failed to parse {LockFileName} at '{FilePath}'; recording only that the lock file exists.",
                    Path.GetFileName(filePath),
                    filePath);
                parseFailed = true;
            }
        }

        return Result(rows, metadata, filePath, parseFailed);
    }

    private static DiscoveryResult Result(
        IReadOnlyList<DiscoveredIntegration> rows, JsonObject metadata, string filePath, bool parseFailed) =>
        new(rows.Count > 0 ? rows : [Marker(metadata, filePath)], IsSupported: true, ParseFailed: parseFailed);

    private static DiscoveredIntegration Marker(JsonObject metadata, string filePath) =>
        new(string.Empty, null, NpmEcosystem.Key, string.Empty, filePath, Metadata: metadata);
}
