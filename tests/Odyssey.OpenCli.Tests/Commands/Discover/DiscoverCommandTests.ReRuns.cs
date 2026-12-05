
namespace Odyssey.OpenCli.Tests.Commands.Discover;

public sealed partial class DiscoverCommandTests
{
    [Test]
    public async Task Discover_ReRun_DoesNotDuplicateRows()
    {
        WriteFile(Path.Combine("src", "App", "App.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """);

        var (first, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);
        var (second, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        await Assert.That(first).IsEqualTo(ExitCodes.Success);
        await Assert.That(second).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Discover_ReRunAfterDependencyRemovedWithoutPrune_KeepsStaleRow()
    {
        var csprojPath = Path.Combine("src", "App", "App.csproj");
        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
                <PackageReference Include="Polly" Version="8.4.0" />
              </ItemGroup>
            </Project>
            """);

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot);
        await Assert.That(await ReadStoredIntegrationsAsync()).Count().IsEqualTo(2);

        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """);

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        var afterSecond = await ReadStoredIntegrationsAsync();
        await Assert.That(afterSecond.Select(i => i.Identifier)).IsEquivalentTo(["FluentValidation", "Polly"]);
    }

    [Test]
    public async Task Discover_ReRunAfterDependencyRemovedWithPrune_DeletesStaleRow()
    {
        var csprojPath = Path.Combine("src", "App", "App.csproj");
        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
                <PackageReference Include="Polly" Version="8.4.0" />
              </ItemGroup>
            </Project>
            """);

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot);
        await Assert.That(await ReadStoredIntegrationsAsync()).Count().IsEqualTo(2);

        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """);

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot, "--prune");

        var afterSecond = await ReadStoredIntegrationsAsync();
        await Assert.That(afterSecond).Count().IsEqualTo(1);
        await Assert.That(afterSecond[0].Identifier).IsEqualTo("FluentValidation");
    }

    [Test]
    public async Task Discover_ReRunAfterDependencyRemovedWithUntrackAbsent_KeepsRowButStopsTracking()
    {
        var csprojPath = Path.Combine("src", "App", "App.csproj");
        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
                <PackageReference Include="Polly" Version="8.4.0" />
              </ItemGroup>
            </Project>
            """);

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("discover", "--path", _repoRoot, "--untrack-absent");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations.Single(i => i.Identifier == "Polly").IsTracked).IsFalse();
        await Assert.That(integrations.Single(i => i.Identifier == "FluentValidation").IsTracked).IsTrue();
    }

    [Test]
    public async Task Discover_PruneAndUntrackAbsentTogether_ReturnsInvalidUsage()
    {
        var (exitCode, _, stderr) = await OdyCli.InvokeAsync(
            "discover", "--path", _repoRoot, "--prune", "--untrack-absent");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("--prune");
        await Assert.That(stderr).Contains("--untrack-absent");
    }

    [Test]
    public async Task Discover_ReRunAfterManifestRemovedWithPrune_PrunesEveryRowForThatManifest()
    {
        var csprojPath = Path.Combine("src", "App", "App.csproj");
        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """);

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot);
        await Assert.That(await ReadStoredIntegrationsAsync()).Count().IsEqualTo(1);

        File.Delete(Path.Combine(_repoRoot, csprojPath));

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot, "--prune");
        await Assert.That(await ReadStoredIntegrationsAsync()).IsEmpty();
    }

    [Test]
    public async Task Discover_ReRunWithUpdatedManifest_UpdatesResolvedVersion()
    {
        var csprojPath = Path.Combine("src", "App", "App.csproj");
        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.1.1" />
              </ItemGroup>
            </Project>
            """);

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        WriteFile(csprojPath, """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="FluentValidation" Version="12.2.0" />
              </ItemGroup>
            </Project>
            """);

        await OdyCli.InvokeAsync("discover", "--path", _repoRoot);

        var integrations = await ReadStoredIntegrationsAsync();
        await Assert.That(integrations).Count().IsEqualTo(1);
        await Assert.That(integrations[0].ResolvedVersion).IsEqualTo("12.2.0");
    }
}
