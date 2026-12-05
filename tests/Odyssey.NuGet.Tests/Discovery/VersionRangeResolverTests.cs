namespace Odyssey.NuGet.Discovery.Tests;

public sealed class VersionRangeResolverTests
{
    [Test]
    public async Task Resolve_BareVersion_ResolvesToTheVersionAsFloorNotExact()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("9.0.1");

        await Assert.That(resolved).IsEqualTo("9.0.1");
        await Assert.That(constraint).IsNull();
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    [Arguments("4", "4.0.0")]
    [Arguments("4.0", "4.0.0")]
    [Arguments("1.0.0.0", "1.0.0")]
    [Arguments("01.2.3", "1.2.3")]
    [Arguments("1.2.3+build.5", "1.2.3")]
    public async Task Resolve_BareVersionInAShortOrLongSpelling_ResolvesToTheSpellingTheRegistryStores(
        string input, string expected)
    {
        var (resolved, _, _) = VersionRangeResolver.Resolve(input);

        await Assert.That(resolved).IsEqualTo(expected);
    }

    [Test]
    public async Task Resolve_FourPartVersion_ResolvesToTheVersion()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("4.8.0.1");

        await Assert.That(resolved).IsEqualTo("4.8.0.1");
        await Assert.That(constraint).IsNull();
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    public async Task Resolve_PrereleaseVersion_ResolvesToTheVersion()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("3.0.0-preview.1");

        await Assert.That(resolved).IsEqualTo("3.0.0-preview.1");
        await Assert.That(constraint).IsNull();
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    public async Task Resolve_BracketedExactVersion_ResolvesToTheVersionAndFlagsItFrozen()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("[1.2.3]");

        await Assert.That(resolved).IsEqualTo("1.2.3");
        await Assert.That(constraint).IsEqualTo("[1.2.3]");
        await Assert.That(isFrozen).IsTrue();
    }

    [Test]
    public async Task Resolve_MinInclusiveRange_ResolvesToTheInclusiveFloor()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("[9.0,)");

        await Assert.That(resolved).IsEqualTo("9.0.0");
        await Assert.That(constraint).IsEqualTo("[9.0,)");
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    public async Task Resolve_ClosedRange_ResolvesToTheInclusiveFloor()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("[1.0,2.0)");

        await Assert.That(resolved).IsEqualTo("1.0.0");
        await Assert.That(constraint).IsEqualTo("[1.0,2.0)");
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    public async Task Resolve_ExclusiveLowerBound_IsNotRepoDeterminable()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("(1.0.0,)");

        await Assert.That(resolved).IsNull();
        await Assert.That(constraint).IsEqualTo("(1.0.0,)");
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    public async Task Resolve_NoLowerBound_IsNotRepoDeterminable()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("(,2.0)");

        await Assert.That(resolved).IsNull();
        await Assert.That(constraint).IsEqualTo("(,2.0)");
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    [Arguments("(1.0,1.0)")]
    [Arguments("(, )")]
    public async Task Resolve_EqualBoundsThatAreNotBothInclusive_IsNotFrozen(string input)
    {
        var (_, _, isFrozen) = VersionRangeResolver.Resolve(input);

        await Assert.That(isFrozen).IsFalse().Because("only [x] is exact; NuGet also parses (1.0,1.0), and (, ) with no bounds at all");
    }

    [Test]
    [Arguments("*")]
    [Arguments("*-*")]
    [Arguments("1.2.*")]
    public async Task Resolve_FloatingRange_IsNotRepoDeterminable(string input)
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve(input);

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
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve(input);

        await Assert.That(resolved).IsNull();
        await Assert.That(constraint).IsNull();
        await Assert.That(isFrozen).IsFalse();
    }

    [Test]
    public async Task Resolve_NonStandardString_TreatedAsPlainVersion()
    {
        var (resolved, constraint, isFrozen) = VersionRangeResolver.Resolve("latest");

        await Assert.That(resolved).IsEqualTo("latest");
        await Assert.That(constraint).IsNull();
        await Assert.That(isFrozen).IsFalse();
    }
}
