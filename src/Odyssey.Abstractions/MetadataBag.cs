using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace Odyssey.Abstractions;

/// <summary>
/// Reads and writes JSON metadata bags. Each ecosystem keeps its entries under its own top-level key
/// (such as <c>nuget</c> or <c>npm</c>), and a writer touches only its own keys.
/// </summary>
public static class MetadataBag
{
    /// <summary>
    /// The object under <paramref name="key"/>, replaced by a new empty one when missing or not an object.
    /// Mutates <paramref name="bag"/>.
    /// </summary>
    public static JsonObject GetOrCreateNamespace(JsonObject bag, string key)
    {
        ArgumentNullException.ThrowIfNull(bag);

        if (bag[key] is JsonObject existing)
            return existing;

        var created = new JsonObject();
        bag[key] = created;
        return created;
    }

    /// <summary>
    /// The string at <paramref name="ns"/>.<paramref name="entry"/>, or null when missing or not a string.
    /// Never throws, because a stored bag may hold any shape.
    /// </summary>
    public static string? ReadString(JsonObject? bag, string ns, string entry) =>
        bag?[ns] is JsonObject section
        && section[entry] is JsonValue value
        && value.TryGetValue<string>(out var s)
            ? s
            : null;

    /// <summary>
    /// The boolean at <paramref name="ns"/>.<paramref name="entry"/>, or null when missing or not a boolean.
    /// </summary>
    public static bool? ReadBool(JsonObject? bag, string ns, string entry) =>
        bag?[ns] is JsonObject section
        && section[entry] is JsonValue value
        && value.TryGetValue<bool>(out var b)
            ? b
            : null;

    /// <summary>
    /// The integer at <paramref name="ns"/>.<paramref name="entry"/>, or null when missing or not an integer.
    /// </summary>
    public static long? ReadLong(JsonObject? bag, string ns, string entry) =>
        bag?[ns] is JsonObject section
        && section[entry] is JsonValue value
        && value.TryGetValue<long>(out var n)
            ? n
            : null;

    /// <summary>
    /// The non-empty strings in the array at <paramref name="ns"/>.<paramref name="entry"/>, or empty when
    /// the array is missing. Other elements are skipped.
    /// </summary>
    public static IReadOnlyList<string> ReadStringArray(JsonObject? bag, string ns, string entry)
    {
        if (bag?[ns] is not JsonObject section || section[entry] is not JsonArray array)
            return [];

        var values = new List<string>(array.Count);
        foreach (var element in array)
        {
            if (element is JsonValue value
                && value.TryGetValue<string>(out var s)
                && !string.IsNullOrEmpty(s))
            {
                values.Add(s);
            }
        }

        return values;
    }

    /// <summary>
    /// Parses a stored bag, or starts a new one, and returns its root with the node under
    /// <paramref name="ns"/>, created when missing. The caller mutates the node and serializes the root.
    /// </summary>
    internal static (JsonObject Root, JsonObject Node) GetOrAdd(string? metadata, string ns, ILogger logger)
    {
        var root = TryParseObject(metadata, logger, WriteOutcome) ?? new JsonObject();
        return (root, GetOrCreateNamespace(root, ns));
    }

    /// <summary>
    /// Parses a stored bag and returns the node under <paramref name="ns"/>. <c>false</c> when the bag is
    /// blank, not a JSON object, or has no such node.
    /// </summary>
    internal static bool TryGet(string? metadata, string ns, ILogger logger, out JsonObject node)
    {
        node = default!;
        if (string.IsNullOrEmpty(metadata))
            return false;

        if (TryParseObject(metadata, logger, ReadOutcome) is not { } root || root[ns] is not JsonObject found)
            return false;

        node = found;
        return true;
    }

    /// <summary>
    /// Merges <paramref name="incoming"/>'s ecosystem nodes into the stored bag entry by entry; false means no write is
    /// needed. A missing key is left alone, since another writer may own it; a key set to JSON null clears the entry.
    /// Top-level values that are not objects are ignored.
    /// </summary>
    public static bool TryMerge(string? metadata, JsonObject incoming, ILogger logger, out string merged)
    {
        var root = TryParseObject(metadata, logger, WriteOutcome) ?? new JsonObject();
        var changed = MergeInto(root, incoming);
        merged = root.ToJsonString();
        return changed;
    }

    /// <summary>
    /// The same merge on a bag already in memory. <paramref name="merged"/> is a copy, so
    /// <paramref name="metadata"/> is left as it was.
    /// </summary>
    public static bool TryMerge(JsonObject? metadata, JsonObject incoming, out JsonObject merged)
    {
        merged = metadata?.DeepClone().AsObject() ?? [];
        return MergeInto(merged, incoming);
    }

    private static bool MergeInto(JsonObject root, JsonObject incoming)
    {
        var changed = false;

        foreach (var (ns, node) in incoming)
        {
            if (node is not JsonObject entries)
                continue;

            var target = GetOrCreateNamespace(root, ns);
            foreach (var (entry, value) in entries)
            {
                if (JsonNode.DeepEquals(target[entry], value))
                    continue;

                target[entry] = value?.DeepClone();
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>
    /// A bag as a JSON object, or <c>null</c> when it is blank, unparseable, or not an object. The last two
    /// are logged.
    /// </summary>
    public static JsonObject? TryParse(string? metadata, ILogger logger) =>
        string.IsNullOrWhiteSpace(metadata) ? null : TryParseObject(metadata, logger, ReadOutcome);

    private const string WriteOutcome = "starting over and dropping the stored value";
    private const string ReadOutcome = "reading it as empty";

    private static JsonObject? TryParseObject(string? metadata, ILogger logger, string outcome)
    {
        if (metadata is null)
            return null;

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(metadata);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex,
                "Version metadata is not valid JSON; {Outcome}.", outcome);
            return null;
        }

        if (parsed is JsonObject root)
            return root;

        logger.LogWarning(
            "Version metadata is {Kind}, not a JSON object; {Outcome}.",
            parsed?.GetType().Name ?? "null", outcome);

        return null;
    }
}
