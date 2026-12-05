using Odyssey.Orchestration.Discovery.Providers;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Discovery.Tests;

public sealed class ManifestFilterTests
{
    [Test]
    [Arguments(".env", true)]
    [Arguments(".env.production", true)]
    [Arguments(".env.local", true)]
    [Arguments("environment.ts", false)]
    public async Task IsManifest_DeclaredNameAndPrefix_MatchesTheNameAndItsVariants(string fileName, bool expected)
    {
        var filter = ManifestFilter.From(
        [
            new FakePatternProvider(exactFileNames: [".env"], fileNamePrefixes: [".env."])
        ], []);

        await Assert.That(filter.IsManifest(fileName)).IsEqualTo(expected);
    }

    [Test]
    public async Task IsManifest_NoPrefixDeclared_DoesNotMatchEnvVariantByItsTrailingSegment()
    {
        var filter = ManifestFilter.From(
        [
            new FakePatternProvider(extensions: [".cs", ".ts", ".json"])
        ], []);

        await Assert.That(filter.IsManifest(".env.production")).IsFalse()
            .Because("Path.GetExtension(\".env.production\") is \".production\", so only a declared prefix can match it");
    }

    [Test]
    public async Task IsEmpty_OnlyFileNamesDeclared_IsFalse()
    {
        var filter = ManifestFilter.From([new FakePatternProvider(exactFileNames: ["package.json"])], []);

        await Assert.That(filter.IsEmpty).IsFalse();
    }

    [Test]
    public async Task IsEmpty_OnlyExtensionsDeclared_IsFalse()
    {
        var filter = ManifestFilter.From([new FakePatternProvider(extensions: [".csproj"])], []);

        await Assert.That(filter.IsEmpty).IsFalse();
    }

    [Test]
    public async Task ShouldTraverse_EmptySegment_IsTrue()
    {
        var filter = ManifestFilter.From([new FakePatternProvider(exactFileNames: ["package.json"])], []);

        await Assert.That(filter.ShouldTraverse("")).IsTrue();
    }
}
