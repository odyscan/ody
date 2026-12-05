using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Odyssey.Abstractions;

/// <summary>
/// A <see cref="RegistryStanding"/> in a metadata bag, as its word under <see cref="Namespace"/>, the only
/// top-level key that is not an ecosystem.
/// </summary>
public static class RegistryStandingBag
{
    /// <summary>
    /// The bag namespace for facts Odyssey derives. Reserved, so no ecosystem may be called <c>odyssey</c>.
    /// </summary>
    public const string Namespace = "odyssey";

    public const string Key = "standing";

    public static readonly Node OfferedNode = new(RegistryStanding.Offered.Word);

    public static readonly Node DelistedNode = new(RegistryStanding.Delisted.Word);

    /// <summary>A bag holding only this standing, so a per-key merge leaves every other entry alone.</summary>
    public static JsonObject Bag(RegistryStanding standing) =>
        new() { [Namespace] = new JsonObject { [Key] = standing.Word } };

    /// <summary>
    /// The standing a bag declares, or null when it declares none, or one outside the closed set, or declares it
    /// unreadably.
    /// </summary>
    public static RegistryStanding? Of(JsonObject? bag) =>
        RegistryStanding.FromWord(MetadataBag.ReadString(bag, Namespace, Key));

    /// <summary>
    /// The <see cref="Namespace"/> node as a detector serializes it, beside its own ecosystem's node.
    /// </summary>
    public sealed record Node([property: JsonPropertyName(Key)] string Standing);
}
