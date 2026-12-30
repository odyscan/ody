namespace Odyssey.Abstractions.Advisories;

/// <summary>
/// One package manager's ways to move a transitive package: re-resolve within the existing ranges, else
/// override, else upgrade the parent. Each command is a format string whose <c>{0}</c> is the package name.
/// </summary>
public sealed record TransitiveFix(string Reresolve, string Override, string Why)
{
    private static readonly IReadOnlyDictionary<string, TransitiveFix> ByLockFileName =
        new Dictionary<string, TransitiveFix>(StringComparer.OrdinalIgnoreCase)
        {
            ["package-lock.json"] = new("npm update {0}", "`overrides` in package.json (npm)", "npm explain {0}"),
            ["yarn.lock"] = new("yarn up -R {0}", "`resolutions` in package.json (yarn)", "yarn why {0}"),
            ["pnpm-lock.yaml"] = new("pnpm update {0}", "`pnpm.overrides` in package.json (pnpm)", "pnpm why {0}"),
            ["packages.lock.json"] = new(
                "dotnet restore --force-evaluate",
                "a direct PackageReference, or `CentralPackageTransitivePinningEnabled` with a PackageVersion (NuGet)",
                "dotnet nuget why {0}"),
        };

    /// <summary>Whether no manifest is among <paramref name="files"/>, so only resolving again changes the version.</summary>
    public static bool AreAllLockFiles(IEnumerable<string> files) =>
        files.All(IsLockFile);

    public static bool IsLockFile(string path) => ByLockFileName.ContainsKey(Path.GetFileName(path));

    /// <summary>The fixes for the package managers that wrote the lock files among <paramref name="files"/>, one each.</summary>
    public static IReadOnlyList<TransitiveFix> For(IEnumerable<string> files) =>
    [
        .. files
            .Select(path => ByLockFileName.GetValueOrDefault(Path.GetFileName(path)))
            .OfType<TransitiveFix>()
            .Distinct(),
    ];
}
