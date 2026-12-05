using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;
using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>The sources, target and pipeline the scan pipeline test classes share.</summary>
internal static class ScanPipelineSetup
{
    internal const string NuGetUrl = "https://api.nuget.org/v3/index.json";

    internal static ScanSourceState Source(
        Guid? id = null,
        string url = NuGetUrl,
        ScanSourceType? type = null,
        string ecosystem = "rest-api",
        string credentialError = "",
        int failureCount = 0,
        ScanSourceStatus status = ScanSourceStatus.Active) =>
        new()
        {
            Id = id ?? Guid.NewGuid(),
            Type = type ?? ScanSourceType.NuGet,
            Ecosystem = ecosystem,
            Url = url,
            CredentialError = credentialError,
            FailureCount = failureCount,
            Status = status,
        };

    internal static ScanTarget Target(
        IReadOnlyList<ScanSourceState> sources,
        Guid? id = null,
        string? latestKnownVersion = "1.0.0") =>
        new(id ?? Guid.NewGuid(), "PaymentApi", "rest-api", "Test.Package", latestKnownVersion, [.. sources]);

    internal static ScanPipeline CreatePipeline(
        IScanStore store,
        IIntegrationScanner scanner,
        IReportWriter? reportWriter = null,
        IEnumerable<IPreScanStep>? preScanSteps = null,
        IEnumerable<ITransitionEnricher>? enrichers = null) =>
        ScanPipelineBuilder.BuildPipeline(store, scanner, reportWriter, steps: new()
        {
            PreScanSteps = preScanSteps,
            TransitionEnrichers = enrichers,
        });

    internal static VersionDelta Delta(string version) =>
        new(version, DateTime.UtcNow, [], null);
}
