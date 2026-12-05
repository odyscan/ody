using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Advisories;
using Odyssey.Abstractions.Reporting;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning;

namespace Odyssey.Tests.Common.Orchestration;

/// <summary>Builds a <see cref="ScanPipeline"/> for a test, with every collaborator not passed in left inert.</summary>
public static class ScanPipelineBuilder
{
    public static ScanPipeline BuildPipeline(
        IScanStore store,
        IIntegrationScanner? scanner = null,
        IReportWriter? reportWriter = null,
        PipelineSteps? steps = null)
    {
        steps ??= new PipelineSteps();
        return new(scanner ?? new FakeIntegrationScanner(),
            reportWriter ?? new NullReportWriter(),
            new ScanPlanner(
                store, steps.PreScanSteps ?? [], steps.MetadataComparers ?? [], NullLogger<ScanPlanner>.Instance),
            new TransitionRecorder(
                store,
                steps.DeltaProcessors ?? [],
                steps.TransitionEnrichers ?? [],
                NullLogger<TransitionRecorder>.Instance),
            new ScanConcluder(store, BuiltInEcosystems.Facts, NullLogger<ScanConcluder>.Instance),
            new RunVersionCatchUp(store, steps.RunVersionsRecordedHooks ?? [], NullLogger<RunVersionCatchUp>.Instance),
            new ScanOutcomeRecorder(store, NullLogger<ScanOutcomeRecorder>.Instance));
    }

    /// <summary>The pipeline's pluggable steps; each defaults to none.</summary>
    public sealed record PipelineSteps
    {
        public IEnumerable<IPreScanStep>? PreScanSteps { get; init; }

        public IEnumerable<ITransitionEnricher>? TransitionEnrichers { get; init; }

        public IEnumerable<IScanDeltaProcessor>? DeltaProcessors { get; init; }

        public IEnumerable<IRunVersionsRecordedHook>? RunVersionsRecordedHooks { get; init; }

        public IEnumerable<IVersionMetadataComparer>? MetadataComparers { get; init; }
    }

    private sealed class NullReportWriter : IReportWriter
    {
        public Task<ReportWriteResult> WriteReportsAsync(ReportWriteContext context, CancellationToken ct) =>
            Task.FromResult(ReportWriteResult.None);
    }
}
