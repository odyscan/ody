using System.Diagnostics;

namespace Odyssey.NuGet;

internal static class NuGetTelemetry
{
    public const string Name = "Odyssey.NuGet";
    public const string DiscoverSpanName = "odyssey.nuget.discover";
    public const string EnrichSourcesSpanName = "odyssey.nuget.enrich_sources_discover";
    public const string DetectSpanName = "odyssey.nuget.detect";
    public static readonly ActivitySource Source = new(Name);
}
