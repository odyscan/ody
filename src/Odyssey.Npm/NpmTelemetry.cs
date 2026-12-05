using System.Diagnostics;

namespace Odyssey.Npm;

internal static class NpmTelemetry
{
    public const string Name = "Odyssey.Npm";
    public const string DiscoverSpanName = "odyssey.npm.discover";
    public const string EnrichSourcesSpanName = "odyssey.npm.enrich_sources_discover";
    public const string DetectSpanName = "odyssey.npm.detect";
    public static readonly ActivitySource Source = new(Name);
}
