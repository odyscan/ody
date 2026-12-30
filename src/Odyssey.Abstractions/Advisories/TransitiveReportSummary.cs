namespace Odyssey.Abstractions.Advisories;

public static class TransitiveReportSummary
{
    /// <summary>
    /// The summary line for a version no integration covers. <paramref name="files"/> are the lock files that resolve
    /// it and the manifests that declare it.
    /// </summary>
    public static string Build(string identifier, string version, IReadOnlyList<string> files, int advisoryCount) =>
        (TransitiveFix.AreAllLockFiles(files)
            ? $"The lock files resolve {identifier} {version} through another dependency"
            : $"The repository also declares {identifier} {version}")
        + $", and {advisoryCount} security {(advisoryCount == 1 ? "advisory affects" : "advisories affect")} it.";
}
