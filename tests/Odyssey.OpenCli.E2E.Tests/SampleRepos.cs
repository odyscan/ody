using System.Globalization;

namespace Odyssey.OpenCli.E2E.Tests;

/// <summary>The sample repositories the E2E flows run against, one per ecosystem.</summary>
internal static class SampleRepos
{
    private const string NextVersionPublishedIso = "2026-01-02T00:00:00.000Z";

    private const string EvolvedVersionPublishedIso = "2026-02-03T00:00:00.000Z";

    internal static readonly IReadOnlyList<Sample> All = [NpmSample(), NuGetSample()];

    private static Sample NpmSample()
    {
        const string toVersion = "4.17.21";
        const string evolvedVersion = "4.17.22";
        return new Sample(
            "npm",
            "lodash",
            "4.17.20",
            toVersion,
            evolvedVersion,
            "package.json",
            WriteNpm,
            registries => registries.LodashVersions.Add((toVersion, NextVersionPublishedIso)),
            registries => registries.LodashVersions.Add((evolvedVersion, EvolvedVersionPublishedIso)),
            async rescanRequests =>
            {
                await Assert.That(rescanRequests).Contains("registry.npmjs.org/lodash");
                await Assert.That(rescanRequests.Where(r => r.StartsWith("registry.npmjs.org/lodash/"))).IsEmpty()
                    .Because("per-version metadata is fetched only above the scan floor, and a re-scan that re-detects "
                        + "every version is invisible in the output, since transitions and reports dedup");
            });
    }

    private static Sample NuGetSample()
    {
        const string toVersion = "2.12.1";
        const string evolvedVersion = "2.12.2";
        return new Sample(
            "nuget",
            "Serilog",
            "2.12.0",
            toVersion,
            evolvedVersion,
            "Sample.csproj",
            WriteNuGet,
            registries => registries.SerilogVersions.Add((toVersion, ParsePublishedIso(NextVersionPublishedIso))),
            registries => registries.SerilogVersions.Add((evolvedVersion, ParsePublishedIso(EvolvedVersionPublishedIso))));
    }

    private static DateTimeOffset ParsePublishedIso(string publishedIso) =>
        DateTimeOffset.Parse(publishedIso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    /// <summary>A caret range, because an exact version would freeze the integration and hide its reports.</summary>
    private static void WriteNpm(string root)
    {
        File.WriteAllText(
            Path.Combine(root, "package.json"),
            """
            {
              "name": "sample-npm-app",
              "version": "1.0.0",
              "dependencies": {
                "lodash": "^4.17.20"
              }
            }
            """);
    }

    private static void WriteNuGet(string root)
    {
        File.WriteAllText(
            Path.Combine(root, "Sample.csproj"),
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Serilog" Version="2.12.*" />
              </ItemGroup>
            </Project>
            """);
    }
}
