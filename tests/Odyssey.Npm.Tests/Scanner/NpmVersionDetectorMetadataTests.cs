using Odyssey.Abstractions.Scanner;
using Odyssey.Npm.Scanner.Tests.Fakes;
using static Odyssey.Npm.Scanner.Tests.NpmVersionDetectorSetup;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionDetectorMetadataTests
{
    [Test]
    public async Task DetectVersionsAsync_PopulatesMetadataWithNpmKey()
    {
        var json = MakePackumentJson(("1.0.0", null, null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata).IsNotNull();
        await Assert.That(result[0].Metadata!.Contains("\"npm\"")).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_DoesNotWriteIsPrerelease()
    {
        var json = MakePackumentJson(("1.0.0", null, null, null), ("2.0.0-beta.1", null, null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(includePrerelease: true), CancellationToken.None)).Versions;

        await Assert.That(result.Count).IsEqualTo(2);
        await Assert.That(result.Select(v => Bag(v)![NpmEcosystem.Key]!.AsObject().ContainsKey("isPrerelease")))
            .All().Satisfy(written => written.IsFalse()).Because("readers tell a prerelease from the version string, so a stored flag could only drift from it");
    }

    [Test]
    public async Task DetectVersionsAsync_MetadataContainsNodeEngineConstraint()
    {
        const string json = """
            {"name":"lodash","dist-tags":{"latest":"1.0.0"},
             "time":{"created":"2020-01-01T00:00:00.000Z"},
             "versions":{"1.0.0":{"name":"lodash","version":"1.0.0","engines":{"node":">=20"}}}}
            """;
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(EnginesJson(result[0])).IsEqualTo("{\"node\":\">=20\"}");
    }

    [Test]
    public async Task DetectVersionsAsync_MetadataContainsLicense()
    {
        var json = MakePackumentJson(("1.0.0", null, null, "Apache-2.0"));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata!.Contains("Apache-2.0")).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_DeprecatedVersion_MetadataContainsIsDeprecatedTrue()
    {
        var json = MakePackumentJson(("1.0.0", null, "Use v2", null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata!.Contains("\"isDeprecated\":true")).IsTrue();
    }

    [Test]
    public async Task DetectVersionsAsync_MetadataCarriesNoVulnerabilityKeys()
    {
        var json = MakePackumentJson(("1.0.0", null, null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result[0].Metadata!.Contains("isVulnerable")).IsFalse().Because("each vulnerability key has one writer, never the scanner: a default here would read as an answer");
        await Assert.That(result[0].Metadata!.Contains("vulnerabilities")).IsFalse();
    }
    [Test]
    public async Task DetectVersionsAsync_Initial_MetadataCarriesNoUnreadKeys()
    {
        var json = MakePackumentJson(("1.0.0", null, null, null));
        var handler = new FakeNpmHttpHandler().AddResponse("lodash", json);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await AssertNoUnreadKeys(result[0]);
    }

    [Test]
    public async Task DetectVersionsAsync_Incremental_MetadataCarriesNoUnreadKeys()
    {
        var abbrJson = MakeAbbreviatedPackumentJson(
            latest: "2.0.0",
            versions: ["1.0.0", "2.0.0"]);
        var versionDocJson = MakeVersionDocumentJson("2.0.0");
        var handler = new FakeNpmHttpHandler()
            .AddResponse("lodash", abbrJson, acceptContains: "vnd.npm.install-v1+json")
            .AddResponse("lodash/2.0.0", versionDocJson);
        var detector = CreateDetector(handler);

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext("1.0.0"), CancellationToken.None)).Versions;

        await AssertNoUnreadKeys(result.Single(v => v.Version == "2.0.0"));
    }

    private static async Task AssertNoUnreadKeys(VersionInfo version)
    {
        var npm = Bag(version)![NpmEcosystem.Key]!.AsObject();
        await Assert.That(npm.ContainsKey("typesPackage")).IsFalse();
        await Assert.That(npm.ContainsKey("distTags")).IsFalse().Because("dist-tags belong to the package, not one version");
        await Assert.That(npm.ContainsKey("publishedAt")).IsFalse().Because("the publish date travels on VersionInfo itself");
    }

    [Test]
    [Arguments("[\"node >= 0.3.6\"]", "[]")]
    [Arguments("\"node >= 0.3.6\"", "[]")]
    [Arguments("{\"node\":18}", "{\"node\":[]}")]
    [Arguments("{\"node\":{\"min\":\"18\"},\"npm\":\">=9\"}", "{\"node\":[],\"npm\":\">=9\"}")]
    public async Task DetectVersionsAsync_NodeEngineThatIsNotAString_KeepsTheVersionAndStoresAPlaceholder(
        string engines, string expected)
    {
        var json = "{\"name\":\"lodash\",\"time\":{},\"versions\":{"
            + "\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\",\"engines\":" + engines + "},"
            + "\"2.0.0\":{\"name\":\"lodash\",\"version\":\"2.0.0\",\"engines\":{\"node\":\">=18\"}}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(EnginesJson(result.Single(v => v.Version == "1.0.0"))).IsEqualTo(expected).Because("reading it as no engines would turn the report's Node check off unseen, so the bag keeps a sign that a constraint was declared");
        await Assert.That(EnginesJson(result.Single(v => v.Version == "2.0.0"))).IsEqualTo("{\"node\":\">=18\"}");
    }

    [Test]
    public async Task DetectVersionsAsync_UnreadableEngineEntry_IsStoredAsAnEmptyPlaceholder()
    {
        var bigValue = "[" + string.Join(",", Enumerable.Repeat("\"x\"", 1000)) + "]";
        var json = "{\"name\":\"lodash\",\"time\":{},\"versions\":{"
            + "\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\",\"engines\":{\"node\":" + bigValue + "}}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        var engines = Bag(result.Single())![NpmEcosystem.Key]![NpmVersionMetadataBag.EnginesKey]!;
        await Assert.That(engines.ToJsonString()).IsEqualTo("{\"node\":[]}").Because("the placeholder stands for a value of any size, so a large one cannot grow the row");
    }

    [Test]
    [Arguments("{\"node\":\">=16\",\"npm\":5}", "{\"node\":\">=16\",\"npm\":[]}")]
    [Arguments("{\"node\":\">=16\",\"node\":\">=18\"}", "{\"node\":\">=18\"}")]
    public async Task DetectVersionsAsync_EnginesMapWithAStringNodeEntry_StoresTheNodeRange(string engines, string expected)
    {
        var json = "{\"name\":\"lodash\",\"time\":{},\"versions\":{"
            + "\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\",\"engines\":" + engines + "}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(EnginesJson(result.Single())).IsEqualTo(expected);
    }

    [Test]
    [Arguments("{\"type\":\"MIT\",\"url\":\"https://example.com/LICENSE\"}", "MIT")]
    [Arguments("[{\"type\":\"MIT\"}]", null)]
    [Arguments("42", null)]
    public async Task DetectVersionsAsync_LicenseThatIsNotAString_KeepsTheVersionAndReadsTheType(
        string license, string? expected)
    {
        var json = "{\"name\":\"lodash\",\"license\":" + license + ",\"time\":{},\"versions\":{"
            + "\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\",\"license\":" + license + "},"
            + "\"2.0.0\":{\"name\":\"lodash\",\"version\":\"2.0.0\",\"license\":\"ISC\"}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        var legacy = Bag(result.Single(v => v.Version == "1.0.0"))![NpmEcosystem.Key]!.AsObject();
        await Assert.That(legacy["license"]?.GetValue<string>()).IsEqualTo(expected);
        await Assert.That(result.Select(v => v.Version)).Contains("2.0.0");
    }

    [Test]
    [Arguments("[\"semver\"]", null)]
    [Arguments("{\"semver\":\"^1.0.0\",\"tap\":1}", "{\"semver\":\"^1.0.0\"}")]
    public async Task DetectVersionsAsync_DependenciesThatAreNotAMapOfStrings_KeepOnlyTheStringEntries(
        string dependencies, string? expected)
    {
        var json = "{\"name\":\"lodash\",\"time\":{},\"versions\":{\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\","
            + "\"dependencies\":" + dependencies + ",\"devDependencies\":" + dependencies + ","
            + "\"peerDependencies\":" + dependencies + ",\"optionalDependencies\":" + dependencies + "}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        var npm = Bag(result.Single())![NpmEcosystem.Key]!.AsObject();
        foreach (var key in new[] { "dependencies", "devDependencies", "peerDependencies", "optionalDependencies" })
            await Assert.That(npm[key]?.ToJsonString()).IsEqualTo(expected);
    }

    [Test]
    [Arguments("{}", "{}")]
    [Arguments("{\"npm\":5}", "{\"npm\":[]}")]
    [Arguments("null", null)]
    public async Task DetectVersionsAsync_EnginesWithNoNodeEntry_StoresNoNodeEntry(string engines, string? expected)
    {
        var json = "{\"name\":\"lodash\",\"time\":{},\"versions\":{"
            + "\"1.0.0\":{\"name\":\"lodash\",\"version\":\"1.0.0\",\"engines\":" + engines + "}}}";
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(EnginesJson(result.Single())).IsEqualTo(expected);
    }
}
