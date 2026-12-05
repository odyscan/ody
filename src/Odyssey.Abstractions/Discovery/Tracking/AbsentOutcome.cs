namespace Odyssey.Abstractions.Discovery.Tracking;

/// <summary>What a run did with absent integrations, so the tracking review shows the state after it.</summary>
/// <param name="Resolution">Whether the run left them tracked, untracked them or pruned them.</param>
/// <param name="Keys">The keys it applied to, spelled as the baseline spells them.</param>
public readonly record struct AbsentOutcome(
    AbsentResolution Resolution,
    IReadOnlyList<(string Ecosystem, string Identifier)> Keys)
{
    public static AbsentOutcome None => new(AbsentResolution.Ignore, []);
}
