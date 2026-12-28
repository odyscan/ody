using Odyssey.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Commands.Report;

/// <summary>Seeds change-report rows into a workspace the way a finished scan leaves them.</summary>
internal static class ReportRows
{
    public static async Task<ChangeReportRecord> SeedAsync(
        string repoRoot, string ecosystem, string identifier, (string From, string To) versions, Row? row = null)
    {
        var (from, to) = versions;
        row ??= new Row();
        var connection = new SqliteWorkspaceConnection(new OdysseyWorkspace(repoRoot));
        var store = new SqliteLocalStore(connection);
        await store.InitializeAsync(CancellationToken.None);

        var now = new DateTime(2026, 5, 24, 12, 0, 0, DateTimeKind.Utc);
        var entry = row.Transitive ? null : await store.UpsertIntegrationAsync(new InventoryEntry
        {
            Id = Guid.NewGuid(),
            Ecosystem = ecosystem,
            Identifier = identifier,
            ResolvedVersion = from,
            ResolvedFeedUrl = "https://api.nuget.org/v3/index.json",
            DiscoveredAt = now,
            UpdatedAt = now,
        }, CancellationToken.None);

        var record = new ChangeReportRecord
        {
            IntegrationId = entry?.Id,
            Ecosystem = ecosystem,
            Identifier = identifier,
            FromVersion = from,
            ToVersion = to,
            IsSuppressed = row.Suppressed,
            FreezeNote = row.Suppressed ? "no security advisory — held out of routine update reports" : string.Empty,
            GeneratedAt = row.GeneratedAt ?? now,
            Content = new ChangeReportContent(
                row.ReleasedAt,
                new ChangeReportResult(
                    row.Summary,
                    Enum.Parse<Severity>(row.Severity),
                    new ChangeReportMetadata(["removed legacy API"], [], row.NewFeatures, []) { LicenseChange = row.LicenseChange }),
                [],
                row.Transitive ? ["package-lock.json"] : ["src/App.csproj"],
                row.Advisories ?? [])
            {
                Standing = row.Standing,
                MigrationGuides = row.MigrationGuides,
                CompareUrl = row.CompareUrl,
            },
        };
        await new ChangeReportStore(connection).UpsertAsync(record, [], CancellationToken.None);
        return record;
    }

    /// <summary>What a seeded row says besides its key; the defaults are a Low, active direct report.</summary>
    internal sealed record Row
    {
        public string Severity { get; init; } = "Low";

        public bool Suppressed { get; init; }

        public DateTime? GeneratedAt { get; init; }

        public string Summary { get; init; } = "Summary.";

        public string[] NewFeatures { get; init; } = [];

        public IReadOnlyList<SecurityAdvisory>? Advisories { get; init; }

        public RegistryStanding? Standing { get; init; }

        public bool Transitive { get; init; }

        public IReadOnlyList<MigrationGuide> MigrationGuides { get; init; } = [];

        public string CompareUrl { get; init; } = string.Empty;

        public LicenseChange? LicenseChange { get; init; }

        public DateTime ReleasedAt { get; init; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    }
}
