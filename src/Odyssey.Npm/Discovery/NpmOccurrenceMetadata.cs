using System.Text.Json.Nodes;
using Odyssey.Abstractions;

namespace Odyssey.Npm.Discovery;

/// <summary>Builds and reads the <c>npm</c> metadata bags the npm discoverers stamp.</summary>
public static class NpmOccurrenceMetadata
{
    private const string SectionKey = "section";
    private const string LockFileTypeKey = "lockFileType";
    private const string NodeVersionKey = "nodeVersion";

    /// <summary>
    /// <c>{ "npm": { "section": .. } }</c>: the manifest section that declared the package, such as
    /// <c>devDependencies</c>.
    /// </summary>
    internal static JsonObject Section(string section) =>
        new() { [NpmEcosystem.Key] = new JsonObject { [SectionKey] = section } };

    /// <summary>
    /// <c>{ "npm": { "lockFileType": .. } }</c>: the package manager whose lock file produced a snapshot
    /// (<c>npm</c>, <c>yarn</c>, <c>pnpm</c>).
    /// </summary>
    internal static JsonObject LockFileType(string lockFileType) =>
        new() { [NpmEcosystem.Key] = new JsonObject { [LockFileTypeKey] = lockFileType } };

    /// <summary>A copy of <paramref name="bag"/> with <c>npm.lockFileType</c> set. The input is not changed.</summary>
    internal static JsonObject WithLockFileType(JsonObject? bag, string lockFileType) =>
        WithEntry(bag, LockFileTypeKey, lockFileType);

    /// <summary>A copy of <paramref name="bag"/> with <c>npm.nodeVersion</c> set. The input is not changed.</summary>
    public static JsonObject WithNodeVersion(JsonObject? bag, string nodeVersion) =>
        WithEntry(bag, NodeVersionKey, nodeVersion);

    internal static string? ReadLockFileType(JsonObject? bag) =>
        MetadataBag.ReadString(bag, NpmEcosystem.Key, LockFileTypeKey);

    public static string? ReadNodeVersion(JsonObject? bag) =>
        MetadataBag.ReadString(bag, NpmEcosystem.Key, NodeVersionKey);

    private static JsonObject WithEntry(JsonObject? bag, string key, string value)
    {
        var clone = bag is null ? [] : (JsonObject)bag.DeepClone();
        MetadataBag.GetOrCreateNamespace(clone, NpmEcosystem.Key)[key] = value;
        return clone;
    }
}
