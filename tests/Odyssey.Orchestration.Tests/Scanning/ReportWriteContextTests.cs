using Odyssey.Orchestration.Scanning.Models;
using Odyssey.Tests.Common.Orchestration;

namespace Odyssey.Orchestration.Tests.Scanning;

/// <summary>
/// A scan has no transitions only when both lists are empty. Either one alone sends the writer down the delta
/// path, so a hand-built context never drops its deltas.
/// </summary>
public sealed class ReportWriteContextTests
{
    private static VersionDelta Delta(string version) => new(version, DateTime.UtcNow, [], null);

    [Test]
    public async Task HasTransitions_WithoutTransitions_IsFalse()
    {
        var context = ReportContexts.WithoutTransitions(Guid.NewGuid(), "1.0.0");

        await Assert.That(context.HasTransitions).IsFalse();
    }

    [Test]
    public async Task HasTransitions_DeltasWithoutTransitionIds_IsTrue()
    {
        var context = ReportContexts.WithTransitions(Guid.NewGuid(), "1.0.0", [Delta("2.0.0")], new Dictionary<string, Guid>());

        await Assert.That(context.HasTransitions).IsTrue();
    }

    [Test]
    public async Task HasTransitions_TransitionIdsWithoutDeltas_IsTrue()
    {
        var context = ReportContexts.WithTransitions(
            Guid.NewGuid(), "1.0.0", [], new Dictionary<string, Guid> { ["2.0.0"] = Guid.NewGuid() });

        await Assert.That(context.HasTransitions).IsTrue();
    }
}
