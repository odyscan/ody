using Odyssey.Abstractions.Discovery;
using Odyssey.Abstractions.Telemetry;
using Odyssey.Tests.Common;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Odyssey.Abstractions.Tests.Discovery;

/// <summary>Each limit sits where it claims, and the counters track nesting and nodes, not just events.</summary>
public sealed class BoundedYamlParserTests
{
    [Test]
    public async Task Load_AtTheDepthCap_Succeeds()
    {
        var content = new string('[', ManifestBounds.MaxDepth)
            + new string(']', ManifestBounds.MaxDepth);

        var yaml = BoundedYamlParser.Load(content);

        await Assert.That(yaml.Documents).Count().IsEqualTo(1);
    }

    /// <summary>One level over, not thousands: a real stack overflow would kill the test host.</summary>
    [Test]
    public async Task Load_OneLevelOverTheDepthCap_Throws()
    {
        var content = new string('[', ManifestBounds.MaxDepth + 1)
            + new string(']', ManifestBounds.MaxDepth + 1);

        await Assert.That(() => BoundedYamlParser.Load(content)).Throws<YamlException>();
    }

    /// <summary>Block style, as real lock files use; the other depth cases use flow style (<c>[[[...]]]</c>).</summary>
    [Test]
    public async Task Load_BlockStyleNestingOverTheDepthCap_Throws()
    {
        var content = string.Concat(Enumerable.Range(0, ManifestBounds.MaxDepth + 1)
            .Select(i => new string(' ', i * 2) + $"k{i}:\n"));

        await Assert.That(() => BoundedYamlParser.Load(content)).Throws<YamlException>();
    }

    [Test]
    public async Task Load_BlockStyleNestingUnderTheDepthCap_Succeeds()
    {
        var content = string.Concat(Enumerable.Range(0, 10)
            .Select(i => new string(' ', i * 2) + $"k{i}:\n"));

        var yaml = BoundedYamlParser.Load(content);

        await Assert.That(yaml.Documents).Count().IsEqualTo(1);
    }

    [Test]
    [Arguments("? &a [*a]\n: x")]
    [Arguments("? &a {k: *a}\n: x")]
    [Arguments("? [1]\n: x")]
    [Arguments("a: 1\n? {b: 1}\n: x")]
    [Arguments("a: [1, {b: {c: 1}}]\n? [1]\n: x")]
    [Arguments("s: &s text\nl: [{*s : 1}]")]
    [Arguments("[[1]: 2]")]
    [Arguments("{a, [1]: 2}")]
    [Arguments("a:\nb:\n? [1]\n: x")]
    [Arguments("a: 1\n---\n? [1]\n: x")]
    public async Task Load_KeyThatIsNotPlainText_IsRefusedAndCounted(string content)
    {
        using var refusals = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.DocumentRefusals);

        await Assert.That(() => BoundedYamlParser.Load(content)).Throws<YamlException>()
            .Because("the reader hashes every key, which such a key can make slow or endless");
        await Assert.That(refusals.Select(m => m.JoinTags("document", "reason")))
            .IsEquivalentTo(["manifest:unsupported_key"]);
    }

    [Test]
    [Arguments("a: &a [1]\nb: *a\nc: [*a, {d: *a}]")]
    [Arguments("a: &a {k: 1}\nb:\n  <<: *a\n  c: 1")]
    [Arguments("? a long key\n: 1\n'quoted': 2\n3: {4: [5]}")]
    [Arguments("a:\nb: {}\nc: []\nd: 1")]
    [Arguments("[a: 1, b: [c: 2]]")]
    [Arguments("a: 1\n---\nb: 2")]
    [Arguments("{a, b: 1}")]
    [Arguments("? a\n? b\n")]
    public async Task Load_PlainTextKeysAndAliasedValues_Succeeds(string content) =>
        await Assert.That(() => BoundedYamlParser.Load(content)).ThrowsNothing();

    [Test]
    public async Task Load_ManySiblingCollections_DoesNotAccumulateDepth()
    {
        var content = string.Join('\n', Enumerable.Range(0, 500).Select(i => $"pkg{i}: {{version: 1.0.0}}"));

        var yaml = BoundedYamlParser.Load(content);

        await Assert.That(((YamlMappingNode)yaml.Documents[0].RootNode).Children).Count().IsEqualTo(500)
            .Because("a depth counter that never unwound would refuse every real lock file");
    }

    /// <summary>The cap is injected, since reaching the real MaxNodes needs a document tens of megabytes wide.</summary>
    [Test]
    public async Task Load_WideShallowDocumentPastTheNodeCap_Throws()
    {
        var content = string.Join('\n', Enumerable.Range(0, 50).Select(i => $"pkg{i}: '{i}'"));

        await Assert.That(() => LoadWithNodeCap(content, maxNodes: 20)).Throws<YamlException>();
    }

    [Test]
    public async Task Load_WideShallowDocumentUnderTheNodeCap_Succeeds()
    {
        var content = string.Join('\n', Enumerable.Range(0, 50).Select(i => $"pkg{i}: '{i}'"));

        var (stream, _) = LoadWithNodeCap(content, maxNodes: 200);

        await Assert.That(((YamlMappingNode)stream.Documents[0].RootNode).Children).Count().IsEqualTo(50)
            .Because("the same shape passes under a higher cap, so the refusal comes from the cap");
    }

    [Test]
    public async Task Load_CountsMappingsAndSequencesAsNodes()
    {
        var (_, nodes) = LoadWithNodeCap("{a: [1]}", BoundedYamlParser.MaxNodes);

        await Assert.That(nodes).IsEqualTo(4)
            .Because("the mapping, the key, the sequence and its item each count");
    }

    [Test]
    public async Task Load_ExactlyAtTheNodeCap_Succeeds()
    {
        var (stream, _) = LoadWithNodeCap("{a: [1]}", maxNodes: 4);

        await Assert.That(stream.Documents).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Load_OverTheDepthCap_CountsTheRefusal()
    {
        using var refusals = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.DocumentRefusals);
        var content = new string('[', ManifestBounds.MaxDepth + 1) + new string(']', ManifestBounds.MaxDepth + 1);

        await Assert.That(() => BoundedYamlParser.Load(content)).Throws<YamlException>();
        await Assert.That(refusals.Select(m => m.JoinTags("document", "reason")))
            .IsEquivalentTo(["manifest:too_deep"]);
    }

    [Test]
    [Arguments("[[[1]]]", 2)]
    [Arguments("? [1]\n: x", 100)]
    public async Task Parser_UsedWithoutLoad_RefusesWithoutCounting(string content, int maxNodes)
    {
        using var refusals = MeterOutcomeCapture.OnThisFlow(OdysseyMetrics.DocumentRefusals);

        await Assert.That(() => LoadWithNodeCap(content, maxNodes)).Throws<YamlException>();
        await Assert.That(refusals).IsEmpty()
            .Because("only Load knows the document is a manifest; another reader counts its own refusals");
    }

    [Test]
    public async Task Load_RealisticLockfile_CostsAFractionOfTheNodeCap()
    {
        var content = string.Join('\n', Enumerable.Range(0, 2_000).Select(i => $"""
            /pkg{i}@1.0.{i}:
              resolution:
                integrity: sha512-{i}
              dependencies:
                dep{i}: 2.0.{i}
            """));

        var (stream, nodes) = LoadWithNodeCap(content, BoundedYamlParser.MaxNodes);

        await Assert.That(((YamlMappingNode)stream.Documents[0].RootNode).Children).Count().IsEqualTo(2_000);
        await Assert.That(nodes * 10).IsLessThan(BoundedYamlParser.MaxNodes)
            .Because("a MaxNodes lowered into range would drop the largest repositories");
    }

    private static (YamlStream Stream, int Nodes) LoadWithNodeCap(string content, int maxNodes)
    {
        var stream = new YamlStream();
        var parser = new BoundedYamlParser(new Parser(new StringReader(content)), maxNodes);
        stream.Load(parser);
        return (stream, parser.NodeCount);
    }
}
