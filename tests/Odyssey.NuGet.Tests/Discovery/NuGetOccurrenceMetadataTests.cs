using System.Text.Json.Nodes;

namespace Odyssey.NuGet.Discovery.Tests;

public sealed class NuGetOccurrenceMetadataTests
{
    [Test]
    public async Task WithTfms_MetadataHasOtherEntries_KeepsThemAndLeavesTheInputAlone()
    {
        var metadata = new JsonObject { ["other"] = 1 };

        var result = NuGetOccurrenceMetadata.WithTfms(metadata, ["net8.0"]);

        var expected = new JsonObject { ["other"] = 1, ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net8.0") } };
        await Assert.That(JsonNode.DeepEquals(result, expected)).IsTrue();
        await Assert.That(JsonNode.DeepEquals(metadata, new JsonObject { ["other"] = 1 })).IsTrue();
    }
}
