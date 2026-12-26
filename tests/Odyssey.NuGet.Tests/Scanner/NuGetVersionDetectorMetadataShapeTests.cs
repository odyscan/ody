using System.Text.Json.Nodes;
using Odyssey.NuGet.Scanner.Tests.Fakes;
using static Odyssey.NuGet.Scanner.Tests.NuGetVersionDetectorTests;

namespace Odyssey.NuGet.Scanner.Tests;

/// <summary>
/// The whole metadata bag a version gets, as written: key names, key order and the nulls that clear an old value.
/// </summary>
public sealed class NuGetVersionDetectorMetadataShapeTests
{
    private static async Task<string> WrittenBag(NuGetVersionMetadata meta)
    {
        var detector = CreateDetector(new FakeServiceIndex(new FakeRegistrationClient([meta])));
        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;
        return result.Single().Metadata!;
    }

    [Test]
    public async Task DetectVersionsAsync_EveryFieldRead_WritesThisBag()
    {
        var meta = new NuGetVersionMetadata(
            Version: "1.0.0",
            PublishedAt: new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            IsPrerelease: false,
            IsListed: false,
            IsDeprecated: true,
            DeprecationMessage: "Use v2",
            AlternatePackageId: "Other.Package",
            LicenseExpression: "MIT",
            TargetFrameworks: ["net8.0"],
            DependencyGroups: new Dictionary<string, IReadOnlyList<NuGetPackageDependency>>
            {
                ["net8.0"] = [new NuGetPackageDependency("Serilog", "[3.0.0, )")],
            });

        const string expected = """
            {"nuget":{"isDeprecated":true,"deprecationMessage":"Use v2","alternatePackageId":"Other.Package",
            "licenseExpression":"MIT","targetFrameworks":["net8.0"],
            "dependencies":{"net8.0":[{"id":"Serilog","versionRange":"[3.0.0, )"}]},"listed":false},
            "odyssey":{"standing":"delisted"}}
            """;

        await Assert.That(await WrittenBag(meta)).IsEqualTo(expected.ReplaceLineEndings(string.Empty));
    }

    [Test]
    public async Task DetectVersionsAsync_NothingRead_WritesEveryKeyWithItsNull()
    {
        const string expected = """
            {"nuget":{"isDeprecated":false,"deprecationMessage":null,"alternatePackageId":"","licenseExpression":null,
            "targetFrameworks":[],"dependencies":{},"listed":true},"odyssey":{"standing":"offered"}}
            """;

        await Assert.That(await WrittenBag(MakeVersion("1.0.0"))).IsEqualTo(expected.ReplaceLineEndings(string.Empty));
    }

    [Test]
    public async Task DetectVersionsAsync_Homepage_IsPassedOnOutsideTheBag()
    {
        const string homepage = "https://example.test/docs";
        var detector = CreateDetector(new FakeServiceIndex(new FakeRegistrationClient([MakeVersion("1.0.0") with { Homepage = homepage }])));

        var version = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions.Single();

        await Assert.That(version.Homepage).IsEqualTo(homepage);
        await Assert.That(version.Metadata!).DoesNotContain(homepage).Because("a new key would restate every stored version");
    }

    [Test]
    public async Task DetectVersionsAsync_AnOverlongDeprecationMessage_IsClamped()
    {
        var meta = MakeVersion("1.0.0") with
        {
            IsDeprecated = true,
            DeprecationMessage = new string('x', MetadataBounds.MaxDeprecationMessageLength * 3),
        };

        var nuget = JsonNode.Parse(await WrittenBag(meta))![NuGetEcosystem.Key]!;

        await Assert.That(nuget["deprecationMessage"]!.GetValue<string>().Length)
            .IsLessThanOrEqualTo(MetadataBounds.MaxDeprecationMessageLength);
    }
}
