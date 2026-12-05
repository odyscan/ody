using System.Text.Json;
using System.Text.Json.Nodes;
using Odyssey.Abstractions.Discovery.Tracking;
using Odyssey.Abstractions.Discovery;
using Odyssey.ConsoleUi.Discovery;

namespace Odyssey.ConsoleUi.Tests.Discovery;

public sealed class TrackingReviewJsonWriterTests
{
    [Test]
    public async Task Write_Envelope_CarriesCommandAndPath()
    {
        var root = Render(TrackingReviewBuilder.Build([Discovered("npm", "react", "18.3.1")], []));

        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("discover");
        await Assert.That(root.GetProperty("path").GetString()).IsEqualTo("/repo");
    }

    [Test]
    public async Task Write_Summary_CountsPerEcosystem()
    {
        var review = TrackingReviewBuilder.Build(
            [Discovered("npm", "react", "18.3.1"), Discovered("npm", "lodash", "4.17.21")],
            [Persisted("npm", "lodash", "4.17.20"), Persisted("npm", "jquery", "3.6.0")]);

        var root = Render(review);

        await Assert.That(root.GetProperty("summary").GetProperty("total").GetInt32()).IsEqualTo(2);
        var npm = root.GetProperty("summary").GetProperty("ecosystems")[0];
        await Assert.That(npm.GetProperty("found").GetInt32()).IsEqualTo(2);
        await Assert.That(npm.GetProperty("new").GetInt32()).IsEqualTo(1);
        await Assert.That(npm.GetProperty("updated").GetInt32()).IsEqualTo(1);
        await Assert.That(npm.GetProperty("removed").GetInt32()).IsEqualTo(1);
    }

    [Test]
    public async Task Write_Integration_EmitsStateTrackingFrozenAndManifests()
    {
        var discovered = new ConsolidatedIntegration("nuget", "Serilog", "3.1.1",
        [
            new IntegrationOccurrence("src/A.csproj", "[3.1.1]", "3.1.1", IsFrozen: true),
        ]);

        var root = Render(TrackingReviewBuilder.Build([discovered], []));

        var integration = root.GetProperty("ecosystems")[0].GetProperty("integrations")[0];
        await Assert.That(integration.GetProperty("identifier").GetString()).IsEqualTo("Serilog");
        await Assert.That(integration.GetProperty("version").GetString()).IsEqualTo("3.1.1");
        await Assert.That(integration.GetProperty("state").GetString()).IsEqualTo("new");
        await Assert.That(integration.GetProperty("isTracked").GetBoolean()).IsTrue();
        await Assert.That(integration.GetProperty("frozen").GetString()).IsEqualTo("frozen");
        await Assert.That(integration.GetProperty("manifests")[0].GetString()).IsEqualTo("src/A.csproj");
    }

    [Test]
    public async Task Write_RemovedIntegration_HasRemovedState()
    {
        var root = Render(TrackingReviewBuilder.Build(
            discovered: [], [Persisted("npm", "jquery", "3.6.0")]));

        var integration = root.GetProperty("ecosystems")[0].GetProperty("integrations")[0];
        await Assert.That(integration.GetProperty("state").GetString()).IsEqualTo("removed");
    }

    [Test]
    public async Task Write_Integration_PreservesOccurrenceDetailAndMetadata()
    {
        var occurrenceBag = new JsonObject { ["nuget"] = new JsonObject { ["tfm"] = new JsonArray("net10.0") } };
        var integrationBag = new JsonObject { ["nuget"] = new JsonObject { ["lockFileType"] = "packages.lock.json" } };
        var discovered = new ConsolidatedIntegration("nuget", "Serilog", "3.1.1",
        [
            new IntegrationOccurrence("src/A.csproj", "[3.1.1]", "3.1.1", IsFrozen: true, Metadata: occurrenceBag),
        ],
        Metadata: integrationBag);

        var integration = Render(TrackingReviewBuilder.Build([discovered], []))
            .GetProperty("ecosystems")[0].GetProperty("integrations")[0];

        await Assert.That(JsonNode.DeepEquals(
            JsonNode.Parse(integration.GetProperty("metadata").GetRawText()), integrationBag)).IsTrue();
        var occurrence = integration.GetProperty("occurrences")[0];
        await Assert.That(occurrence.GetProperty("manifestPath").GetString()).IsEqualTo("src/A.csproj");
        await Assert.That(occurrence.GetProperty("constraint").GetString()).IsEqualTo("[3.1.1]");
        await Assert.That(occurrence.GetProperty("resolvedVersion").GetString()).IsEqualTo("3.1.1");
        await Assert.That(occurrence.GetProperty("isFrozen").GetBoolean()).IsTrue();
        await Assert.That(JsonNode.DeepEquals(
            JsonNode.Parse(occurrence.GetProperty("metadata").GetRawText()), occurrenceBag)).IsTrue();
    }

    [Test]
    public async Task Write_RowWithScope_EmitsScopeField()
    {
        var root = Render(TrackingReviewBuilder.BuildFromPersisted(
            [Persisted("nuget", "acme.internal", "1.0.0", scope: "Private")]));

        var integration = root.GetProperty("ecosystems")[0].GetProperty("integrations")[0];
        await Assert.That(integration.GetProperty("scope").GetString()).IsEqualTo("Private");
    }

    [Test]
    public async Task Write_NoRowHasScope_OmitsScopeField()
    {
        var root = Render(TrackingReviewBuilder.BuildFromPersisted(
            [Persisted("npm", "react", "18.3.1")]));

        var integration = root.GetProperty("ecosystems")[0].GetProperty("integrations")[0];
        await Assert.That(integration.TryGetProperty("scope", out _)).IsFalse();
    }

    [Test]
    public async Task Write_MixedScope_EmitsFieldOnEveryRowWithNullForUnscoped()
    {
        var root = Render(TrackingReviewBuilder.BuildFromPersisted(
        [
            Persisted("nuget", "acme.internal", "1.0.0", scope: "Private"),
            Persisted("nuget", "newtonsoft.json", "13.0.3"),
        ]));

        var integrations = root.GetProperty("ecosystems")[0].GetProperty("integrations");
        foreach (var integration in integrations.EnumerateArray())
        {
            await Assert.That(integration.TryGetProperty("scope", out var scope)).IsTrue();
            var expected = integration.GetProperty("identifier").GetString() == "acme.internal";
            await Assert.That(scope.ValueKind == JsonValueKind.Null).IsEqualTo(!expected);
        }
    }

    [Test]
    public async Task Write_Summary_ReportsRemovedCountSeparately()
    {
        var review = TrackingReviewBuilder.Build(
            [Discovered("npm", "react", "18.3.1")],
            [Persisted("npm", "jquery", "3.6.0")]);

        var summary = Render(review).GetProperty("summary");

        await Assert.That(summary.GetProperty("total").GetInt32()).IsEqualTo(1).Because("total leaves out removed rows");
        await Assert.That(summary.GetProperty("removed").GetInt32()).IsEqualTo(1);
    }

    private static JsonElement Render(TrackingReview review)
    {
        using var writer = new StringWriter();
        TrackingReviewJsonWriter.Write(writer, "discover", "/repo", review, pretty: false);
        return JsonDocument.Parse(writer.ToString()).RootElement.Clone();
    }

    private static ConsolidatedIntegration Discovered(string ecosystem, string identifier, string? version) =>
        new(ecosystem, identifier, version,
            [new IntegrationOccurrence($"{identifier}/manifest", null, version, IsFrozen: false)]);

    private static PersistedIntegration Persisted(
        string ecosystem, string identifier, string? version, string? scope = null) =>
        new(ecosystem, identifier, version, IsTracked: true, FrozenState.None, [$"{identifier}/manifest"], Scope: scope);
}
