using System.Text.Json;
using System.Text.Json.Nodes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed class NpmVersionMetadataTests
{
    [Test]
    public async Task From_WithDeprecatedVersion_SetsIsDeprecated()
    {
        var doc = new NpmVersionDocument { Name = "test-pkg", Version = "1.0.0", Deprecated = "Use v2 instead." };
        var meta = NpmVersionMetadata.From(doc);

        await Assert.That(meta.IsDeprecated).IsTrue();
        await Assert.That(meta.DeprecationMessage).IsEqualTo("Use v2 instead.");
    }

    [Test]
    public async Task From_WithoutDeprecated_IsDeprecatedFalse()
    {
        var doc = MakeVersionDoc("1.0.0");
        var meta = NpmVersionMetadata.From(doc);

        await Assert.That(meta.IsDeprecated).IsFalse();
        await Assert.That(meta.DeprecationMessage).IsNull();
    }

    [Test]
    public async Task From_WithEmptyDeprecated_IsNotDeprecated()
    {
        var doc = new NpmVersionDocument { Name = "test-pkg", Version = "1.0.0", Deprecated = "" };
        var meta = NpmVersionMetadata.From(doc);

        await Assert.That(meta.IsDeprecated).IsFalse();
        await Assert.That(meta.DeprecationMessage).IsNull();
    }

    [Test]
    public async Task From_WithExportsMap_HasExportsMapTrue()
    {
        var doc = new NpmVersionDocument
        {
            Name = "test-pkg",
            Version = "1.0.0",
            Exports = JsonDocument.Parse("{\".\":\"./index.js\"}").RootElement
        };
        var meta = NpmVersionMetadata.From(doc);

        await Assert.That(meta.HasExportsMap).IsTrue();
    }

    [Test]
    [Arguments("""{".":"./index.js","./react":{"types":"./react.d.ts"},"./internal/*":null}""", ".,./react,!./internal/*")]
    [Arguments("""{"import":"./index.mjs","require":"./index.cjs"}""", ".")]
    [Arguments("\"./index.js\"", ".")]
    [Arguments("null", "")]
    public async Task From_ReadsTheImportPathsOfTheExportsMap(string exports, string expected)
    {
        await Assert.That(string.Join(',', ImportPathsOf(exports))).IsEqualTo(expected);
    }

    [Test]
    public async Task From_MoreImportPathsThanTheLimit_KeepsNone()
    {
        var exports = new JsonObject(Enumerable.Range(0, NpmImportPaths.MaxCount + 1)
            .Select(i => KeyValuePair.Create<string, JsonNode?>($"./{i}", "./index.js")));

        await Assert.That(ImportPathsOf(exports.ToJsonString())).IsEmpty();
    }

    [Test]
    public async Task From_AnImportPathOverTheLengthLimit_KeepsNone()
    {
        var exports = new JsonObject { ["."] = "./index.js", ["./" + new string('a', NpmImportPaths.MaxLength)] = "./a.js" };

        await Assert.That(ImportPathsOf(exports.ToJsonString())).IsEmpty();
    }

    private static IReadOnlyList<string> ImportPathsOf(string exports) =>
        NpmVersionMetadata.From(new NpmVersionDocument { Exports = JsonDocument.Parse(exports).RootElement }).ImportPaths;

    [Test]
    public async Task From_MapsLicenseAndEngines()
    {
        var doc = new NpmVersionDocument
        {
            Name = "test-pkg",
            Version = "1.0.0",
            License = "Apache-2.0",
            Engines = JsonDocument.Parse("{\"node\":\">=18.0.0\"}").RootElement
        };
        var meta = NpmVersionMetadata.From(doc);

        await Assert.That(meta.License).IsEqualTo("Apache-2.0");
        await Assert.That(meta.Engines!["node"]!.GetValue<string>()).IsEqualTo(">=18.0.0");
    }

    [Test]
    public async Task From_MapsDependencies()
    {
        var doc = new NpmVersionDocument
        {
            Name = "test-pkg",
            Version = "1.0.0",
            Dependencies = new Dictionary<string, string> { ["tslib"] = "^2.3.0" },
            DevDependencies = new Dictionary<string, string> { ["typescript"] = "^5.0.0" },
            PeerDependencies = new Dictionary<string, string> { ["rxjs"] = "^7.0.0" },
            OptionalDependencies = new Dictionary<string, string> { ["fsevents"] = "^2.3.2" }
        };
        var meta = NpmVersionMetadata.From(doc);

        await Assert.That(meta.Dependencies!["tslib"]).IsEqualTo("^2.3.0");
        await Assert.That(meta.DevDependencies!["typescript"]).IsEqualTo("^5.0.0");
        await Assert.That(meta.PeerDependencies!["rxjs"]).IsEqualTo("^7.0.0");
        await Assert.That(meta.OptionalDependencies!["fsevents"]).IsEqualTo("^2.3.2");
    }

    [Test]
    public async Task From_WithTypesField_HasTypesTrue()
    {
        var doc = new NpmVersionDocument { Name = "test-pkg", Version = "1.0.0", Types = "./index.d.ts" };
        var meta = NpmVersionMetadata.From(doc);
        await Assert.That(meta.HasTypes).IsTrue();
    }

    [Test]
    public async Task From_WithTypingsField_HasTypesTrue()
    {
        var doc = new NpmVersionDocument { Name = "test-pkg", Version = "1.0.0", Typings = "./index.d.ts" };
        var meta = NpmVersionMetadata.From(doc);
        await Assert.That(meta.HasTypes).IsTrue();
    }

    [Test]
    public async Task From_WithoutTypes_HasTypesFalse()
    {
        var doc = MakeVersionDoc("1.0.0");
        var meta = NpmVersionMetadata.From(doc);
        await Assert.That(meta.HasTypes).IsFalse();
    }

    [Test]
    public async Task From_WithUnpackedSize_MapsSize()
    {
        var doc = new NpmVersionDocument { Name = "test-pkg", Version = "1.0.0", Dist = new NpmDistInfo { UnpackedSize = 512_000 } };
        var meta = NpmVersionMetadata.From(doc);
        await Assert.That(meta.UnpackedSize).IsEqualTo(512_000L);
    }

    [Test]
    public async Task From_MapsModuleType()
    {
        var doc = new NpmVersionDocument { Name = "test-pkg", Version = "1.0.0", Type = "module" };
        var meta = NpmVersionMetadata.From(doc);
        await Assert.That(meta.ModuleType).IsEqualTo("module");
    }

    private static NpmVersionDocument MakeVersionDoc(string version) =>
        new() { Name = "test-pkg", Version = version };
}
