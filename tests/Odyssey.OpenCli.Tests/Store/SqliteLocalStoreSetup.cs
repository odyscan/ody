using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

internal static class SqliteLocalStoreSetup
{
    internal static async Task<InventoryEntry?> FindIntegrationAsync(SqliteLocalStore store, string ecosystem, string identifier) =>
        (await store.ListIntegrationsAsync(CancellationToken.None))
            .SingleOrDefault(e => e.Ecosystem == ecosystem && e.Identifier == identifier);

    internal static InventoryEntry SampleIntegration(string name, string version, string ecosystem = "nuget")
    {
        var now = new DateTime(2026, 5, 23, 9, 0, 0, DateTimeKind.Utc);
        return new InventoryEntry
        {
            Id = Guid.NewGuid(),
            Ecosystem = ecosystem,
            Identifier = name,
            ResolvedVersion = version,
            DiscoveredAt = now,
            UpdatedAt = now,
        };
    }
}
