using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>What an online scan with no sources hands the report writer; a test sets what it needs with <c>with</c>.</summary>
public static class ReportContexts
{
    public static ReportWriteContext WithoutTransitions(Guid integrationId, string latestKnownVersion) =>
        WithTransitions(integrationId, latestKnownVersion, [], new Dictionary<string, Guid>());

    public static ReportWriteContext WithTransitions(
        Guid integrationId,
        string latestKnownVersion,
        IReadOnlyList<VersionDelta> versionDeltas,
        IReadOnlyDictionary<string, Guid> versionToTransitionId) =>
        new(integrationId, latestKnownVersion, versionDeltas, versionToTransitionId) { Online = true, Sources = [] };
}
