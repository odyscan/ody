using System.Text.Json.Nodes;

namespace Odyssey.OpenCli.Commands.Tracking;

/// <summary>
/// Writes the <c>ody track</c> / <c>ody untrack</c> result as one JSON object. <c>integrations</c> holds only
/// the rows that changed.
/// </summary>
internal static class TrackingJsonWriter
{
    public static void Write(TextWriter output, string commandName, TrackingOutcome outcome, bool pretty)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(commandName);
        ArgumentNullException.ThrowIfNull(outcome);

        var integrations = new JsonArray();
        foreach (var integration in outcome.Changed)
        {
            integrations.Add(new JsonObject
            {
                ["ecosystem"] = integration.Ecosystem,
                ["identifier"] = integration.Identifier,
            });
        }

        var scope = new JsonObject
        {
            ["identifiers"] = new JsonArray([.. outcome.Filter.IdentifierPatterns.Select(p => (JsonNode)p)]),
            ["ecosystems"] = new JsonArray([.. outcome.Filter.Ecosystems.Select(e => (JsonNode)e)]),
        };

        var patterns = new JsonArray([.. outcome.Patterns.Select(p => (JsonNode)new JsonObject
        {
            ["identifier"] = p.Identifier,
            ["matched"] = p.Matched,
            ["changed"] = p.Changed,
            ["alreadyInState"] = p.AlreadyInState,
        })]);

        var root = new JsonObject
        {
            ["command"] = commandName,
            ["tracked"] = outcome.Tracked,
            ["scope"] = scope,
            ["matched"] = outcome.MatchedCount,
            ["changed"] = outcome.Changed.Count,
            ["alreadyInState"] = outcome.AlreadyInState,
            ["patterns"] = patterns,
            ["integrations"] = integrations,
        };

        output.WriteLine(root.ToJsonString(pretty ? CliBootstrapper.PrettyJson : CliBootstrapper.CompactJson));
        output.Flush();
    }
}
