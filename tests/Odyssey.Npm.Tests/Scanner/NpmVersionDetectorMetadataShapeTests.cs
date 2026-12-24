using Odyssey.Npm.Scanner.Tests.Fakes;
using static Odyssey.Npm.Scanner.Tests.NpmVersionDetectorSetup;

namespace Odyssey.Npm.Scanner.Tests;

/// <summary>
/// The whole metadata bag a version gets, as written: key names, key order, escaping and the nulls that clear an
/// old value.
/// </summary>
public sealed class NpmVersionDetectorMetadataShapeTests
{
    [Test]
    public async Task DetectVersionsAsync_EveryFieldRead_WritesThisBag()
    {
        const string json = """
            {"name":"lodash","time":{},"versions":{"1.0.0":{"name":"lodash","version":"1.0.0",
             "deprecated":"Use v2","license":"MIT","engines":{"node":">=20"},
             "dependencies":{"a":"^1.0.0"},"devDependencies":{"b":"^2.0.0"},
             "peerDependencies":{"c":"^3.0.0"},"optionalDependencies":{"d":"^4.0.0"},
             "type":"module","exports":{".":"./index.js"},"types":"index.d.ts",
             "dist":{"unpackedSize":1234}}}}
            """;
        const string expected = """
            {"npm":{"isDeprecated":true,"deprecationMessage":"Use v2","license":"MIT","engines":{"node":"\u003E=20"},
            "dependencies":{"a":"^1.0.0"},"peerDependencies":{"c":"^3.0.0"},"devDependencies":{"b":"^2.0.0"},
            "optionalDependencies":{"d":"^4.0.0"},"moduleType":"module","hasExportsMap":true,"importPaths":["."],
            "hasTypes":true,"unpackedSize":1234},"odyssey":{"standing":"offered"}}
            """;
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Single().Metadata).IsEqualTo(expected.ReplaceLineEndings(string.Empty));
    }

    [Test]
    public async Task DetectVersionsAsync_NothingRead_WritesEveryKey()
    {
        const string json = """{"name":"lodash","time":{},"versions":{"1.0.0":{"name":"lodash","version":"1.0.0"}}}""";
        const string expected = """
            {"npm":{"isDeprecated":false,"deprecationMessage":null,"license":null,"engines":null,"dependencies":null,
            "peerDependencies":null,"devDependencies":null,"optionalDependencies":null,"moduleType":null,
            "hasExportsMap":false,"importPaths":[],"hasTypes":false,"unpackedSize":null},"odyssey":{"standing":"offered"}}
            """;
        var detector = CreateDetector(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = (await detector.DetectVersionsAsync(MakeSource(), MakeContext(), CancellationToken.None)).Versions;

        await Assert.That(result.Single().Metadata).IsEqualTo(expected.ReplaceLineEndings(string.Empty));
    }
}
