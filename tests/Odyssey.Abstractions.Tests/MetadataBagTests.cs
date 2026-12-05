using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests;

public sealed class MetadataBagTests
{
    [Test]
    public async Task ReadString_WithStringValue_ReturnsIt()
    {
        var bag = new JsonObject { ["npm"] = new JsonObject { ["nodeVersion"] = "18.16.0" } };
        await Assert.That(MetadataBag.ReadString(bag, "npm", "nodeVersion")).IsEqualTo("18.16.0");
    }

    [Test]
    public async Task ReadString_WithNumberValue_ReturnsNull()
    {
        var bag = new JsonObject { ["npm"] = new JsonObject { ["nodeVersion"] = 18 } };
        await Assert.That(MetadataBag.ReadString(bag, "npm", "nodeVersion")).IsNull();
    }

    [Test]
    public async Task ReadString_WhenNamespaceIsNotAnObject_ReturnsNull()
    {
        var bag = new JsonObject { ["npm"] = "not-an-object" };
        await Assert.That(MetadataBag.ReadString(bag, "npm", "nodeVersion")).IsNull();
    }

    [Test]
    public async Task ReadString_WithNullBagOrMissingKeys_ReturnsNull()
    {
        await Assert.That(MetadataBag.ReadString(null, "npm", "nodeVersion")).IsNull();
        await Assert.That(MetadataBag.ReadString(new JsonObject(), "npm", "nodeVersion")).IsNull();
    }

    [Test]
    public async Task ReadStringArray_WithStringArray_ReturnsStringsSkippingNonStrings()
    {
        var bag = new JsonObject
        {
            ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net10.0", 42, "net8.0") }
        };
        await Assert.That(MetadataBag.ReadStringArray(bag, "nuget", "tfm"))
            .IsEquivalentTo(new[] { "net10.0", "net8.0" });
    }

    [Test]
    public async Task ReadStringArray_WhenValueIsNotAnArray_ReturnsEmpty()
    {
        var bag = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = "net10.0" } };
        await Assert.That(MetadataBag.ReadStringArray(bag, "nuget", "tfm")).IsEmpty();
    }

    [Test]
    public async Task ReadStringArray_WithNullBagOrMissingKeys_ReturnsEmpty()
    {
        await Assert.That(MetadataBag.ReadStringArray(null, "nuget", "tfm")).IsEmpty();
        await Assert.That(MetadataBag.ReadStringArray(new JsonObject(), "nuget", "tfm")).IsEmpty();
    }

    [Test]
    public async Task TryMerge_LeavesEntriesTheIncomingBagDoesNotName()
    {
        const string stored = """{"npm":{"isDeprecated":false,"license":"MIT","osvEnrichedAt":"2026-01-01T00:00:00Z"}}""";
        var incoming = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } };

        var changed = MetadataBag.TryMerge(stored, incoming, NullLogger.Instance, out var merged);

        await Assert.That(changed).IsTrue();
        var npm = JsonNode.Parse(merged)!["npm"]!;
        await Assert.That(npm["isDeprecated"]!.GetValue<bool>()).IsTrue();
        await Assert.That(npm["license"]!.GetValue<string>()).IsEqualTo("MIT")
            .Because("several writers share one bag, each owning its own keys");
        await Assert.That(npm["osvEnrichedAt"]!.GetValue<string>()).IsEqualTo("2026-01-01T00:00:00Z");
    }

    [Test]
    public async Task TryMerge_WithAnExplicitNull_ClearsTheStoredEntry()
    {
        const string stored = """{"nuget":{"licenseExpression":"MIT","osvEnrichedAt":"2026-01-01T00:00:00Z"}}""";
        var incoming = new JsonObject { ["nuget"] = new JsonObject { ["licenseExpression"] = null } };

        var changed = MetadataBag.TryMerge(stored, incoming, NullLogger.Instance, out var merged);

        await Assert.That(changed).IsTrue();
        var nuget = JsonNode.Parse(merged)!["nuget"]!.AsObject();
        await Assert.That(nuget.ContainsKey("licenseExpression")).IsTrue();
        await Assert.That(nuget["licenseExpression"]).IsNull()
            .Because("a missing key keeps what is stored; an explicit null clears it, such as a lifted deprecation");
        await Assert.That(nuget["osvEnrichedAt"]!.GetValue<string>()).IsEqualTo("2026-01-01T00:00:00Z");
    }

    [Test]
    public async Task TryMerge_WithAnExplicitNullOverAnAbsentEntry_ReportsNoChange()
    {
        const string stored = """{"nuget":{"isDeprecated":false}}""";
        var incoming = new JsonObject { ["nuget"] = new JsonObject { ["licenseExpression"] = null } };

        await Assert.That(MetadataBag.TryMerge(stored, incoming, NullLogger.Instance, out _)).IsFalse();
    }

    [Test]
    public async Task TryMerge_LeavesOtherEcosystemNodesAlone()
    {
        const string stored = """{"npm":{"isDeprecated":false},"nuget":{"listed":true}}""";
        var incoming = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } };

        MetadataBag.TryMerge(stored, incoming, NullLogger.Instance, out var merged);

        await Assert.That(JsonNode.Parse(merged)!["nuget"]!["listed"]!.GetValue<bool>()).IsTrue();
    }

    [Test]
    public async Task TryMerge_WhenEveryEntryAlreadyMatches_ReportsNoChange()
    {
        const string stored = """{"npm":{"isDeprecated":false,"license":"MIT"}}""";
        var incoming = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = false } };

        await Assert.That(MetadataBag.TryMerge(stored, incoming, NullLogger.Instance, out _)).IsFalse();
    }

    [Test]
    public async Task TryMerge_WithNoStoredBag_StartsAFreshDocument()
    {
        var incoming = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } };

        var changed = MetadataBag.TryMerge(null, incoming, NullLogger.Instance, out var merged);

        await Assert.That(changed).IsTrue();
        await Assert.That(JsonNode.Parse(merged)!["npm"]!["isDeprecated"]!.GetValue<bool>()).IsTrue();
    }

    [Test]
    public async Task TryMerge_WithABagInMemory_LeavesTheStoredBagAsItWas()
    {
        var stored = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = false } };
        var incoming = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } };

        var changed = MetadataBag.TryMerge(stored, incoming, out var merged);

        await Assert.That(changed).IsTrue();
        await Assert.That(merged["npm"]!["isDeprecated"]!.GetValue<bool>()).IsTrue();
        await Assert.That(stored.ToJsonString()).IsEqualTo("""{"npm":{"isDeprecated":false}}""")
            .Because("a scan merges into the bag it read only to decide whether to write, so that bag must not change");
    }

    [Test]
    public async Task TryMerge_WithUnparseableStoredBag_WarnsAndStartsOver()
    {
        var logger = new CapturingLogger<MetadataBagTests>();
        var incoming = new JsonObject { ["npm"] = new JsonObject { ["isDeprecated"] = true } };

        var changed = MetadataBag.TryMerge("{not json", incoming, logger, out var merged);

        await Assert.That(changed).IsTrue();
        await Assert.That(logger.Warnings).HasSingleItem();
        await Assert.That(JsonNode.Parse(merged)!["npm"]!["isDeprecated"]!.GetValue<bool>()).IsTrue();
    }

    [Test]
    [Arguments("{not json")]
    [Arguments("[1, 2]")]
    public async Task TryGet_WithUnreadableStoredBag_WarnsWithoutClaimingTheValueIsLost(string metadata)
    {
        var logger = new CapturingLogger<MetadataBagTests>();

        var found = MetadataBag.TryGet(metadata, "npm", logger, out _);

        await Assert.That(found).IsFalse();
        await Assert.That(logger.Warnings).HasSingleItem();
        await Assert.That(logger.Warnings.Single()).DoesNotContain("losing the stored value");
    }

    [Test]
    public async Task GetOrAdd_WithAStoredBag_KeepsItsOtherNamespaces()
    {
        var (root, node) = MetadataBag.GetOrAdd("{\"a\":{\"k\":1}}", "b", NullLogger.Instance);

        await Assert.That(root["a"]?["k"]?.GetValue<int>()).IsEqualTo(1);
        await Assert.That(ReferenceEquals(root["b"], node)).IsTrue();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task TryGet_WithABlankBag_IsFalse(string? metadata)
    {
        await Assert.That(MetadataBag.TryGet(metadata, "npm", NullLogger.Instance, out _)).IsFalse();
    }

    [Test]
    public async Task TryGet_WithTheNamespacePresent_ReturnsItsNode()
    {
        var found = MetadataBag.TryGet("{\"npm\":{\"k\":\"v\"}}", "npm", NullLogger.Instance, out var node);

        await Assert.That(found).IsTrue();
        await Assert.That(node["k"]?.GetValue<string>()).IsEqualTo("v");
    }

    [Test]
    [Arguments(null)]
    [Arguments(" ")]
    public async Task TryParse_WithABlankBag_IsNullWithoutAWarning(string? metadata)
    {
        var logger = new CapturingLogger<MetadataBagTests>();

        await Assert.That(MetadataBag.TryParse(metadata, logger)).IsNull();
        await Assert.That(logger.Warnings).IsEmpty().Because("blank means nothing is stored, not that a stored bag is broken");
    }

    [Test]
    public async Task TryParse_WithAnObject_ReturnsIt()
    {
        var bag = MetadataBag.TryParse("{\"npm\":{\"k\":\"v\"}}", NullLogger.Instance);

        await Assert.That(bag?["npm"]?["k"]?.GetValue<string>()).IsEqualTo("v");
    }
}
