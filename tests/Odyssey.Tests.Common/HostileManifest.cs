namespace Odyssey.Tests.Common;

/// <summary>
/// Hostile manifest fragments the discoverer tests embed to check the manifest size and depth limits.
/// </summary>
public static class HostileManifest
{
    /// <summary>
    /// Brackets nested 64 deep. As a property value on a root object that is one level past the depth
    /// cap, the shallowest input that must be refused. Valid in both JSON and YAML.
    /// </summary>
    /// <remarks>A literal, so it cannot grow with the cap; <c>ManifestBoundsTests</c> pins the cap to 64.</remarks>
    public static string OverDeepBranch { get; } = new string('[', 64) + new string(']', 64);
}
