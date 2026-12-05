using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery.Tracking;

public sealed class AbsentIntegrationExtensionsTests
{
    private static ConsolidatedIntegration Discovered(string ecosystem, string identifier) =>
        new(ecosystem, identifier, "1.0.0", []);

    private static PersistedIntegration Persisted(string ecosystem, string identifier, bool isTracked = true) =>
        new(ecosystem, identifier, "1.0.0", isTracked, FrozenState.None, []);

    private static (string Ecosystem, string Identifier) Key(PersistedIntegration p) => (p.Ecosystem, p.Identifier);

    [Test]
    public async Task AbsentFrom_AStoredRowTheWalkDidNotFind_IsAbsent()
    {
        PersistedIntegration[] stored = [Persisted("npm", "react"), Persisted("npm", "left-pad")];

        var absent = stored.AbsentFrom([Discovered("npm", "react")], [], DiscoveryFilter.None, Key);

        await Assert.That(absent.Select(a => a.Identifier)).IsEquivalentTo(["left-pad"]);
    }

    [Test]
    public async Task AbsentFrom_ARowOutsideTheFilter_IsNeverAbsent()
    {
        PersistedIntegration[] stored = [Persisted("nuget", "Serilog"), Persisted("npm", "@acme/ui"), Persisted("npm", "react")];

        var absent = stored.AbsentFrom([], [], new DiscoveryFilter(["npm"], "@acme/*"), Key);

        await Assert.That(absent.Select(a => a.Identifier)).IsEquivalentTo(["@acme/ui"]);
    }

    [Test]
    public async Task AbsentFrom_ARowInAnEcosystemWhoseManifestFailed_IsNeverAbsent()
    {
        PersistedIntegration[] stored = [Persisted("npm", "left-pad"), Persisted("nuget", "Serilog")];

        var absent = stored.AbsentFrom([], ["NPM"], DiscoveryFilter.None, Key);

        await Assert.That(absent.Select(a => a.Identifier)).IsEquivalentTo(["Serilog"]);
    }

    [Test]
    public async Task AbsentFrom_KeysDifferingOnlyInCase_AreDifferentIntegrations()
    {
        PersistedIntegration[] stored = [Persisted("nuget", "Serilog")];

        var absent = stored.AbsentFrom([Discovered("nuget", "serilog")], [], DiscoveryFilter.None, Key);

        await Assert.That(absent).Count().IsEqualTo(1)
            .Because("the store keeps \"Serilog\" and \"serilog\" as two rows");
    }

    [Test]
    public async Task After_Prune_DropsThePrunedRows()
    {
        IReadOnlyList<PersistedIntegration> baseline = [Persisted("npm", "react"), Persisted("npm", "left-pad")];

        var after = baseline.After(new AbsentOutcome(AbsentResolution.Prune, [("npm", "left-pad")]));

        await Assert.That(after.Select(a => a.Identifier)).IsEquivalentTo(["react"]);
    }

    [Test]
    public async Task After_Untrack_KeepsTheRowsUntracked()
    {
        IReadOnlyList<PersistedIntegration> baseline = [Persisted("npm", "react"), Persisted("npm", "left-pad")];

        var after = baseline.After(new AbsentOutcome(AbsentResolution.Untrack, [("npm", "left-pad")]));

        await Assert.That(after.Single(a => a.Identifier == "left-pad").IsTracked).IsFalse();
        await Assert.That(after.Single(a => a.Identifier == "react").IsTracked).IsTrue();
    }

    [Test]
    public async Task After_Ignore_LeavesTheBaseline()
    {
        IReadOnlyList<PersistedIntegration> baseline = [Persisted("npm", "left-pad")];

        var after = baseline.After(new AbsentOutcome(AbsentResolution.Ignore, [("npm", "left-pad")]));

        await Assert.That(after).IsSameReferenceAs(baseline);
    }
}
