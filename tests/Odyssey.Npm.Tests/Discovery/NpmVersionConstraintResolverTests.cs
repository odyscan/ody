namespace Odyssey.Npm.Discovery.Tests;

public sealed class NpmVersionConstraintResolverTests
{
    [Test]
    [Arguments("1.2.3", "1.2.3")]
    [Arguments("=1.2.3", "1.2.3")]
    [Arguments("v1.2.3", "1.2.3")]
    [Arguments("1.2.3-beta.1", "1.2.3-beta.1")]
    [Arguments("1.0.0+build.5", "1.0.0+build.5")]
    public async Task Resolve_BareExactVersion_IsFrozen(string input, string expected)
    {
        var (resolved, constraint, isFrozen) = NpmVersionConstraintResolver.Resolve(input);

        await Assert.That(resolved).IsEqualTo(expected);
        await Assert.That(constraint).IsNull();
        await Assert.That(isFrozen).IsTrue();
    }

    [Test]
    [Arguments("^19.0.0")]
    [Arguments("~1.2.3")]
    [Arguments(">=2.0.0")]
    [Arguments("<3.0.0")]
    [Arguments("1.2.x")]
    [Arguments("1.x")]
    [Arguments("*")]
    [Arguments("1")]
    [Arguments("1.2")]
    [Arguments("1.2.3 - 2.0.0")]
    [Arguments("1.0.0 || 2.0.0")]
    public async Task Resolve_Range_HasNoOfflineResolvedVersion(string input)
    {
        var (resolved, constraint, isFrozen) = NpmVersionConstraintResolver.Resolve(input);

        await Assert.That(resolved).IsNull();
        await Assert.That(constraint).IsEqualTo(input);
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    [Arguments("latest")]
    [Arguments("next")]
    [Arguments("workspace:^")]
    [Arguments("npm:other-pkg@1.2.3")]
    [Arguments("github:owner/repo")]
    [Arguments("v")]
    [Arguments("=v")]
    public async Task Resolve_TagOrNonRegistrySpec_HasNoOfflineResolvedVersion(string input)
    {
        var (resolved, constraint, isFrozen) = NpmVersionConstraintResolver.Resolve(input);

        await Assert.That(resolved).IsNull();
        await Assert.That(constraint).IsEqualTo(input);
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Resolve_NullOrWhitespace_ReturnsAllEmpty(string? input)
    {
        var (resolved, constraint, isFrozen) = NpmVersionConstraintResolver.Resolve(input);

        await Assert.That(resolved).IsNull();
        await Assert.That(constraint).IsNull();
        await Assert.That(isFrozen).IsFalse();
    }
}
