
namespace Odyssey.OpenCli.Tests.Commands.Details;

public sealed class DetailsCommandTests
{
    [Test]
    public async Task Details_HelpFlag_ListsBothEcosystems()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("details", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("nuget");
        await Assert.That(stdout).Contains("npm");
    }

    [Test]
    public async Task DetailsNuGet_HelpFlag_ExitsZeroWithDescription()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("details", "nuget", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--registry");
    }

    [Test]
    public async Task DetailsNpm_HelpFlag_ExitsZeroWithDescription()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("details", "npm", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--registry");
    }

    [Test]
    public async Task DetailsNuGet_NoPackage_ExitsWithFailure()
    {
        var (exit, _, _) = await OdyCli.InvokeAsync("details", "nuget");

        await Assert.That(exit).IsNotEqualTo(ExitCodes.Success);
    }

    [Test]
    public async Task DetailsNpm_NoPackage_ExitsWithFailure()
    {
        var (exit, _, _) = await OdyCli.InvokeAsync("details", "npm");

        await Assert.That(exit).IsNotEqualTo(ExitCodes.Success);
    }

    [Test]
    public async Task DetailsNpm_ScopedPackageId_IsNotTreatedAsResponseFile()
    {
        var (_, _, stderr) = await OdyCli.InvokeAsync("details", "npm", "@angular/core", "--help");

        await Assert.That(stderr).DoesNotContain("response file")
            .Because("System.CommandLine reads a leading '@' as a response file by default; the CLI turns that off");
        await Assert.That(stderr).DoesNotContain("Error reading");
    }

    [Test]
    [Arguments("npm")]
    [Arguments("nuget")]
    public async Task Details_BlankPackageId_RefusesWithTheCommandLabel(string ecosystem)
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync("details", ecosystem, " ");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr.TrimEnd()).IsEqualTo($"ody details {ecosystem}: a package id is required.");
    }

    [Test]
    [Arguments(
        "nuget",
        "Get full details for one NuGet package.",
        "Exact NuGet package ID (e.g. 'FluentValidation').",
        "V3 Service Index URL of the NuGet feed. Defaults to nuget.org.",
        "https://api.nuget.org/v3/index.json")]
    [Arguments(
        "npm",
        "Get full details for one npm package.",
        "Full npm package name, including any scope (e.g. 'lodash' or '@angular/core').",
        "Base URL of the npm registry. Defaults to registry.npmjs.org.",
        "https://registry.npmjs.org")]
    public async Task Details_EachEcosystem_HasItsTextsAndDefaultRegistry(
        string ecosystem, string description, string packageHelp, string registryHelp, string defaultRegistry)
    {
        var root = CliBootstrapper.BuildRootCommand(TestLogFolder.Path);
        var command = root.Subcommands.Single(c => c.Name == "details").Subcommands.Single(c => c.Name == ecosystem);
        var package = command.Arguments.Single();
        var registry = command.Options.Single(o => o.Name == "--registry");

        await Assert.That(command.Description).IsEqualTo(description);
        await Assert.That(package.Name).IsEqualTo("packageId");
        await Assert.That(package.Description).IsEqualTo(packageHelp);
        await Assert.That(registry.Description).IsEqualTo(registryHelp);
        await Assert.That(registry.Aliases).IsEquivalentTo(["-r"]);
        await Assert.That(root.Parse(["details", ecosystem, "pkg"]).GetValue<string>("--registry"))
            .IsEqualTo(defaultRegistry);
    }
}
