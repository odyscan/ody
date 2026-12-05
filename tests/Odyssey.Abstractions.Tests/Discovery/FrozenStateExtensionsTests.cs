
namespace Odyssey.Abstractions.Discovery.Tests;

public sealed class FrozenStateExtensionsTests
{
    [Test]
    public async Task ToFrozenState_Empty_IsNone()
    {
        await Assert.That(Array.Empty<bool>().ToFrozenState()).IsEqualTo(FrozenState.None);
    }

    [Test]
    public async Task ToFrozenState_AllExact_IsFrozen()
    {
        await Assert.That(new[] { true, true }.ToFrozenState()).IsEqualTo(FrozenState.Frozen);
    }

    [Test]
    public async Task ToFrozenState_NoneExact_IsNone()
    {
        await Assert.That(new[] { false, false }.ToFrozenState()).IsEqualTo(FrozenState.None);
    }

    [Test]
    public async Task ToFrozenState_Mixed_IsPartial()
    {
        await Assert.That(new[] { true, false }.ToFrozenState()).IsEqualTo(FrozenState.Partial);
    }

    [Test]
    public async Task ToFrozenState_SingleExact_IsFrozen()
    {
        await Assert.That(new[] { true }.ToFrozenState()).IsEqualTo(FrozenState.Frozen);
    }
}
