namespace Odyssey.NuGet.Scanner;

/// <summary>
/// A direct dependency of a version for one target framework. <paramref name="VersionRange"/> is a NuGet range,
/// such as <c>[8.0.0, 9.0.0)</c>.
/// </summary>
public sealed record NuGetPackageDependency(string Id, string VersionRange);
