using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Odyssey.Orchestration;

internal static class OrchestrationTelemetry
{
    public const string Name = "Odyssey.Orchestration";
    public static readonly ActivitySource Source = new(Name);
    public static readonly Meter Meter = new(Name);

    public const string DiscoverSpanName = "odyssey.integration.discover";
    public const string EnrichmentResolveSpanName = "odyssey.enrichment.resolve";
    public const string ScanSpanName = "odyssey.scanner.run";
    public const string DetectSpanName = "odyssey.scanner.detect";
    public const string EnrichSpanName = "odyssey.scanner.enrich";

    /// <summary>Counts enrichment sources resolved, tagged by whether they came from reuse or a live probe.</summary>
    public static readonly Counter<long> EnrichmentSourcesResolved =
        Meter.CreateCounter<long>("odyssey.enrichment.sources_resolved");

    public const string EcosystemTag = "ecosystem";
    public const string IntegrationNameTag = "integration.name";
    public const string OutcomeTag = "enrichment.outcome";
    public const string CountTag = "enrichment.count";

    public const string OutcomeReuse = "reuse";
    public const string OutcomeProbe = "probe";
    public const string OutcomeListed = "listed";
    public const string OutcomeEmpty = "empty";
    public const string OutcomeNoDiscoverer = "no-discoverer";
    public const string OutcomeFailed = "failed";
}
