namespace Odyssey.Npm;

internal static class NpmRegistryUrl
{
    /// <summary>
    /// The packument URL for <paramref name="packageId"/>, or false when it is not a safe path segment.
    /// </summary>
    /// <remarks>
    /// Returns false, not throws: one crafted manifest entry is skipped, not a failed source.
    /// </remarks>
    internal static bool TryForPackage(string registryUrl, string packageId, out string url)
    {
        if (!packageId.TryToNpmRegistryPathSegment(out var segment))
        {
            url = string.Empty;
            return false;
        }

        url = $"{registryUrl.TrimEnd('/')}/{segment}";
        return true;
    }
}
