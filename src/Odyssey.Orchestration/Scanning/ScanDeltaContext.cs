namespace Odyssey.Orchestration.Scanning;

/// <summary>The scan an <see cref="IScanDeltaProcessor"/> runs in.</summary>
public sealed record ScanDeltaContext(Guid IntegrationId);
