using Odyssey.Abstractions.Discovery;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class PackageVersionTests
{
    private static readonly StringComparer AnyCase = StringComparer.OrdinalIgnoreCase;
    private static readonly StringComparer Exact = StringComparer.Ordinal;

    [Test]
    [Arguments("ECO", "Some.Package", "1.0.0-BETA", true)]
    [Arguments("eco", "some.package", "1.0.0-beta", false)]
    [Arguments("other", "Some.Package", "1.0.0-beta", false)]
    [Arguments("eco", "Other.Package", "1.0.0-beta", false)]
    [Arguments("eco", "Some.Package", "1.0.0", false)]
    public async Task Equals_WithExactNames_IgnoresLetterCaseOnlyInEcosystemAndVersion(
        string ecosystem, string identifier, string version, bool same)
    {
        var package = new PackageVersion("eco", "Some.Package", "1.0.0-beta", Exact);

        await Assert.That(package.Equals(new PackageVersion(ecosystem, identifier, version, Exact))).IsEqualTo(same);
    }

    [Test]
    public async Task ASet_WithNamesInAnyCase_HoldsEachVersionOnce()
    {
        HashSet<PackageVersion> versions =
        [
            new("eco", "Some.Package", "1.0.0", AnyCase),
            new("eco", "some.package", "1.0.0", AnyCase),
            new("eco", "some.package", "2.0.0", AnyCase),
        ];

        await Assert.That(versions.Select(v => v.Version)).IsEquivalentTo(["1.0.0", "2.0.0"]);
    }

    [Test]
    public async Task Equals_WithDifferentNameRules_IsFalseBothWays()
    {
        var anyCase = new PackageVersion("eco", "some.package", "1.0.0", AnyCase);
        var exact = new PackageVersion("eco", "some.package", "1.0.0", Exact);

        await Assert.That(anyCase.Equals(exact)).IsFalse();
        await Assert.That(exact.Equals(anyCase)).IsFalse();
    }
}
