using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.ConsoleUi.Tests.Discovery;

public sealed class TrackingChoiceTests
{
    [Test]
    public async Task ForRow_WithScope_IncludesScopeInLabel()
    {
        var choice = TrackingChoice.ForRow(Row("nuget", "acme.internal", scope: "Private"));

        await Assert.That(choice.Label).Contains("Private");
    }

    [Test]
    public async Task ForRow_WithoutScope_OmitsScopeFromLabel()
    {
        var choice = TrackingChoice.ForRow(Row("npm", "react", scope: null));

        await Assert.That(choice.Label).DoesNotContain("[[");
        await Assert.That(choice.Label).DoesNotContain("Private");
    }

    private static ReviewRow Row(string ecosystem, string identifier, string? scope) =>
        new(ecosystem, identifier, "1.0.0", IsTracked: true, FrozenState.None,
            [$"{identifier}/manifest"], ReviewState.Unchanged, Scope: scope);
}
