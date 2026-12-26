namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>What a repository held when it was last listed, in UTC, as a host stores it.</summary>
public sealed record KeptMigrationGuides(DateTime ListedAt, MigrationGuideListing Listing);
