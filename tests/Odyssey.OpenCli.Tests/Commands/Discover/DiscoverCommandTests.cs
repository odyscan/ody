using System.Text.Json;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Discover;

public sealed partial class DiscoverCommandTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly string _repoRoot;

    public DiscoverCommandTests()
    {
        _temp = TempWorkspace.Create("odyssey-discover");
        _repoRoot = _temp.Root;
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task Discover_NoEnrichmentFlag_IsRejected()
    {
        var (exitCode, _, stderr) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot, "--no-enrichment");

        await Assert.That(exitCode).IsEqualTo(1);
        await Assert.That(stderr).Contains("Unrecognized command or argument '--no-enrichment'.");
    }

    [Test]
    public async Task Discover_NuGetCsproj_PersistsIntegrationsToSqliteStore()
    {
        WriteFile(Path.Combine("src", "App", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
                <PackageReference Include="Polly" Version="8.4.0" />
              </ItemGroup>
            </Project>
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations).Count().IsEqualTo(2);
        await Assert.That(integrations.Any(i =>
            i.Ecosystem == "nuget" &&
            i.Identifier == "FluentValidation" &&
            i.ResolvedVersion == "12.1.1")).IsTrue();
        await Assert.That(integrations.Any(i =>
            i.Ecosystem == "nuget" &&
            i.Identifier == "Polly" &&
            i.ResolvedVersion == "8.4.0")).IsTrue();
    }

    [Test]
    public async Task Discover_PackageJson_PersistsNpmIntegrations()
    {
        WriteFile(Path.Combine("web", "package.json"), """
            {
              "name": "web",
              "version": "1.0.0",
              "dependencies": {
                "react": "^19.0.0",
                "axios": "^1.7.0"
              }
            }
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();

        var react = integrations.Single(i => i.Ecosystem == "npm" && i.Identifier == "react");
        await Assert.That(react.ResolvedVersion).IsNull().Because("a caret range has no offline version");
        await Assert.That(integrations.Any(i => i.Ecosystem == "npm" && i.Identifier == "axios")).IsTrue();

        var reactOccurrences = await ReadOccurrencesAsync(react.Id);
        await Assert.That(reactOccurrences).Count().IsEqualTo(1);
        await Assert.That(reactOccurrences[0].Constraint).IsEqualTo("^19.0.0")
            .Because("the raw constraint is kept for a later resolve");
        await Assert.That(reactOccurrences[0].ManifestPath).IsEqualTo("web/package.json");
    }

    [Test]
    public async Task Discover_PackagesConfig_PersistsLegacyNuGetIntegrations()
    {
        WriteFile(Path.Combine("Legacy", "packages.config"), """
            <?xml version="1.0" encoding="utf-8"?>
            <packages>
              <package id="Newtonsoft.Json" version="13.0.3" targetFramework="net48" />
              <package id="EntityFramework" version="6.4.4" targetFramework="net48" />
            </packages>
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations.Any(i =>
            i.Ecosystem == "nuget" &&
            i.Identifier == "Newtonsoft.Json" &&
            i.ResolvedVersion == "13.0.3")).IsTrue();
        await Assert.That(integrations.Any(i => i.Identifier == "EntityFramework")).IsTrue();
    }

    [Test]
    public async Task Discover_DirectoryPackagesProps_PersistsCpmVersions()
    {
        WriteFile("Directory.Packages.props", """
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="Serilog" Version="3.1.1" />
                <PackageVersion Include="System.Text.Json" Version="10.0.5" />
              </ItemGroup>
            </Project>
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations.Any(i =>
            i.Identifier == "Serilog" &&
            i.ResolvedVersion == "3.1.1")).IsTrue();
        await Assert.That(integrations.Any(i => i.Identifier == "System.Text.Json")).IsTrue();
    }

    [Test]
    public async Task Discover_TextOutput_RendersHumanReadableSummary()
    {
        WriteFile(Path.Combine("src", "App", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """);

        var (exitCode, stdout, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("FluentValidation");
        await Assert.That(stdout).Contains("nuget");
    }

    [Test]
    public async Task Discover_JsonFlag_EmitsExpectedShape()
    {
        WriteFile(Path.Combine("src", "App", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """);
        WriteFile(Path.Combine("web", "package.json"), """
            { "dependencies": { "react": "^19.0.0" } }
            """);

        var (exitCode, stdout, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot, "--json");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;

        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("discover");
        await Assert.That(root.GetProperty("path").GetString()).IsEqualTo(Path.GetFullPath(_repoRoot));

        var ecosystems = root.GetProperty("ecosystems");
        await Assert.That(ecosystems.GetArrayLength()).IsEqualTo(2);

        var summary = root.GetProperty("summary");
        await Assert.That(summary.GetProperty("total").GetInt32()).IsEqualTo(2);
        var foundByEcosystem = summary.GetProperty("ecosystems").EnumerateArray()
            .ToDictionary(e => e.GetProperty("ecosystem").GetString()!, e => e.GetProperty("found").GetInt32());
        await Assert.That(foundByEcosystem["nuget"]).IsEqualTo(1);
        await Assert.That(foundByEcosystem["npm"]).IsEqualTo(1);

        await Assert.That(stdout.TrimEnd('\r', '\n').Contains('\n')).IsFalse();
    }

    [Test]
    public async Task Discover_PathDoesNotExist_ReturnsInvalidUsage()
    {
        var missing = Path.Combine(Path.GetTempPath(), "odyssey-discover-missing-" + Guid.NewGuid().ToString("N"));

        var (exitCode, _, stderr) = await OdyCli.InvokeAsync("discover", "--path", missing);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains(missing);
    }

    [Test]
    public async Task Discover_EmptyRepository_ExitsZeroAndPersistsNothing()
    {
        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations).IsEmpty();
    }

    [Test]
    public async Task Discover_DotnetToolsManifest_PersistsToolsFromDotConfigDirectory()
    {
        WriteFile(Path.Combine(".config", "dotnet-tools.json"), """
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": { "version": "9.0.0", "commands": ["dotnet-ef"] },
                "dotnet-format": { "version": "8.3.359304", "commands": ["dotnet-format"] }
              }
            }
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations.Any(i =>
            i.Ecosystem == "nuget" &&
            i.Identifier == "dotnet-ef" &&
            i.ResolvedVersion == "9.0.0")).IsTrue();
        await Assert.That(integrations.Any(i =>
            i.Ecosystem == "nuget" &&
            i.Identifier == "dotnet-format" &&
            i.ResolvedVersion == "8.3.359304")).IsTrue();
    }

    [Test]
    public async Task Discover_WithEcosystemAndNameScope_PersistsOnlyMatchingIntegrations()
    {
        WriteFile(Path.Combine("src", "App", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Microsoft.Extensions.Http" Version="10.0.0" />
                <PackageReference Include="Serilog" Version="3.1.0" />
              </ItemGroup>
            </Project>
            """);
        WriteFile(Path.Combine("web", "package.json"), """{ "dependencies": { "react": "18.2.0" } }""");

        var (exitCode, _, _) = await OdyCli.InvokeAsync(
            "discover", "--path", _repoRoot, "--ecosystem", "nuget", "--name", "Microsoft.*");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var names = (await ReadStoredIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();
        await Assert.That(names).IsEquivalentTo(["Microsoft.Extensions.Http"]);
    }

    [Test]
    public async Task Discover_WithIdentifierScope_PersistsOnlyMatchingIntegrations()
    {
        WriteFile(Path.Combine("src", "App", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Microsoft.Extensions.Http" Version="10.0.0" />
                <PackageReference Include="Serilog" Version="3.1.0" />
              </ItemGroup>
            </Project>
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync(
            "discover", "--path", _repoRoot, "--identifier", "Microsoft.*");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var names = (await ReadStoredIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();
        await Assert.That(names).IsEquivalentTo(["Microsoft.Extensions.Http"]);
    }

    [Test]
    public async Task Discover_WithShortIdentifierAlias_PersistsOnlyMatchingIntegrations()
    {
        WriteFile(Path.Combine("src", "App", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Microsoft.Extensions.Http" Version="10.0.0" />
                <PackageReference Include="Serilog" Version="3.1.0" />
              </ItemGroup>
            </Project>
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync(
            "discover", "--path", _repoRoot, "-i", "Serilog");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var names = (await ReadStoredIntegrationsAsync()).Select(i => i.Identifier).ToHashSet();
        await Assert.That(names).IsEquivalentTo(["Serilog"]);
    }

    [Test]
    public async Task Discover_UnknownEcosystem_ReturnsInvalidUsage()
    {
        WriteFile(Path.Combine("src", "App", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><PackageReference Include="Serilog" Version="3.1.0" /></ItemGroup>
            </Project>
            """);

        var (exitCode, _, stderr) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot, "--ecosystem", "pipy");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("pipy");
    }

    [Test]
    public async Task Discover_SamePackageInTwoManifests_IsOneIntegrationWithTwoOccurrences()
    {
        WriteFile(Path.Combine("src", "A", "A.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Serilog" Version="4.0.0" />
              </ItemGroup>
            </Project>
            """);
        WriteFile(Path.Combine("src", "B", "B.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Serilog" Version="4.0.0" />
              </ItemGroup>
            </Project>
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations).Count().IsEqualTo(1);
        await Assert.That(integrations[0].Identifier).IsEqualTo("Serilog");
        await Assert.That(integrations[0].ResolvedVersion).IsEqualTo("4.0.0");

        var occurrences = await ReadOccurrencesAsync(integrations[0].Id);
        await Assert.That(occurrences.Select(o => o.ManifestPath))
            .IsEquivalentTo(new[] { "src/A/A.csproj", "src/B/B.csproj" });
    }

    [Test]
    public async Task Discover_CentralPackageManagement_ResolvesVersionFromPropsThroughVersionlessReference()
    {
        WriteFile("Directory.Packages.props", """
            <Project>
              <ItemGroup>
                <PackageVersion Include="Polly" Version="8.4.1" />
              </ItemGroup>
            </Project>
            """);
        WriteFile(Path.Combine("src", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Polly" />
              </ItemGroup>
            </Project>
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);
        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();
        var polly = integrations.Single(i => i.Identifier == "Polly");
        await Assert.That(polly.ResolvedVersion).IsEqualTo("8.4.1");
    }

    private async Task<IReadOnlyList<InventoryEntry>> ReadStoredIntegrationsAsync()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(workspace));
        await store.InitializeAsync(CancellationToken.None);
        return await store.ListIntegrationsAsync(CancellationToken.None);
    }

    private async Task<IReadOnlyList<OccurrenceRecord>> ReadOccurrencesAsync(Guid integrationId)
    {
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(new OdysseyWorkspace(_repoRoot)));
        await store.InitializeAsync(CancellationToken.None);
        return await store.ListOccurrencesAsync(integrationId, CancellationToken.None);
    }

    private void WriteFile(string relativePath, string content)
    {
        var full = Path.Combine(_repoRoot, relativePath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllText(full, content);
    }
}
