
namespace Odyssey.OpenCli.Tests.Commands.Search;

public sealed class SearchCommandTests
{
    [Test]
    public async Task Search_HelpFlag_ListsBothEcosystems()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("search", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("nuget");
        await Assert.That(stdout).Contains("npm");
    }

    [Test]
    public async Task SearchNuGet_HelpFlag_ExitsZeroWithDescription()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("search", "nuget", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--take");
        await Assert.That(stdout).Contains("--registry");
    }

    [Test]
    public async Task SearchNpm_HelpFlag_ExitsZeroWithDescription()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("search", "npm", "--help");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        await Assert.That(stdout).Contains("--take");
        await Assert.That(stdout).Contains("--registry");
    }

    [Test]
    public async Task SearchNuGet_NoQuery_ExitsWithFailure()
    {
        var (exit, _, _) = await OdyCli.InvokeAsync("search", "nuget");

        await Assert.That(exit).IsNotEqualTo(ExitCodes.Success);
    }

    [Test]
    public async Task SearchNpm_NoQuery_ExitsWithFailure()
    {
        var (exit, _, _) = await OdyCli.InvokeAsync("search", "npm");

        await Assert.That(exit).IsNotEqualTo(ExitCodes.Success);
    }

    [Test]
    [Arguments("npm")]
    [Arguments("nuget")]
    public async Task Search_BlankQuery_RefusesWithTheCommandLabel(string ecosystem)
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync("search", ecosystem, " ");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr.TrimEnd()).IsEqualTo($"ody search {ecosystem}: a query is required.");
    }

    [Test]
    [Arguments("npm")]
    [Arguments("nuget")]
    public async Task Search_TakeZero_RefusesWithTheCommandLabel(string ecosystem)
    {
        var (exit, _, stderr) = await OdyCli.InvokeAsync("search", ecosystem, "lodash", "--take", "0");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr.TrimEnd()).IsEqualTo($"ody search {ecosystem}: --take must be greater than zero.");
    }

    [Test]
    [Arguments(
        "nuget",
        "Search a NuGet V3 feed for packages matching a query.",
        "Search terms for the NuGet feed (e.g. 'FluentValidation').",
        "V3 Service Index URL of the NuGet feed. Defaults to nuget.org.",
        "https://api.nuget.org/v3/index.json")]
    [Arguments(
        "npm",
        "Search an npm registry for packages matching a query.",
        "Search terms for the npm registry (e.g. 'lodash').",
        "Base URL of the npm registry. Defaults to registry.npmjs.org.",
        "https://registry.npmjs.org")]
    public async Task Search_EachEcosystem_HasItsTextsAndDefaults(
        string ecosystem, string description, string queryHelp, string registryHelp, string defaultRegistry)
    {
        var root = CliBootstrapper.BuildRootCommand(TestLogFolder.Path);
        var command = root.Subcommands.Single(c => c.Name == "search").Subcommands.Single(c => c.Name == ecosystem);
        var query = command.Arguments.Single();
        var registry = command.Options.Single(o => o.Name == "--registry");
        var take = command.Options.Single(o => o.Name == "--take");
        var parsed = root.Parse(["search", ecosystem, "lodash"]);

        await Assert.That(command.Description).IsEqualTo(description);
        await Assert.That(query.Name).IsEqualTo("query");
        await Assert.That(query.Description).IsEqualTo(queryHelp);
        await Assert.That(registry.Description).IsEqualTo(registryHelp);
        await Assert.That(take.Description).IsEqualTo("Maximum number of results to return.");
        await Assert.That(parsed.GetValue<string>("--registry")).IsEqualTo(defaultRegistry);
        await Assert.That(parsed.GetValue<int>("--take")).IsEqualTo(20);
    }
}
