using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning;

/// <summary>An enrichment source with its descriptor and enricher, resolved once per scan.</summary>
internal sealed record EnricherBinding(ConfiguredSource Source, SourceDescriptor Descriptor, IVersionEnricher Enricher);
