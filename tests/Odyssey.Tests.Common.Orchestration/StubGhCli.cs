namespace Odyssey.Tests.Common.Orchestration;

/// <summary>
/// A gh CLI lookup that always comes back empty. Without it the token fallback runs the real <c>gh</c>,
/// so a build agent signed in to GitHub leaks a live token into tests of an anonymous scan.
/// </summary>
public static class StubGhCli
{
    public static Func<CancellationToken, Task<string?>> None { get; } = _ => Task.FromResult<string?>(null);
}
