using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Repl;

public sealed class ReplWorkspaceDispatchTests : IDisposable
{
    private readonly List<TempWorkspace> _repos = [];

    public void Dispose()
    {
        foreach (var repo in _repos)
        {
            repo.Dispose();
        }
    }

    [Test]
    public async Task Repl_DiscoverCommand_DispatchesAgainstWorkspaceAndPersistsInventory()
    {
        var repo = CreateRepo();
        WriteFile(repo, "package.json", """
            { "dependencies": { "react": "^19.0.0", "axios": "^1.7.0" } }
            """);

        var (console, _) = ReplTestHarness.CreateConsole();
        var input = new FakeReplInputSource("discover", "exit");
        var state = new ReplSessionState(repo);
        var root = CliBootstrapper.BuildRootCommand();

        var exitCode = await ReplSession.RunAsync(
            input,
            new ReplSessionContext(console, new StringWriter(), ReplTestHarness.Config(root), state),
            CancellationToken.None);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var integrations = await ReadStoredIntegrationsAsync(repo);
        await Assert.That(integrations.Any(i => i.Ecosystem == "npm" && i.Identifier == "react")).IsTrue();
        await Assert.That(integrations.Any(i => i.Ecosystem == "npm" && i.Identifier == "axios")).IsTrue();
    }

    [Test]
    public async Task Repl_CdThenDiscover_UsesTheSwitchedWorkspace()
    {
        var first = CreateRepo();
        WriteFile(first, "package.json", """
            { "dependencies": { "react": "^19.0.0" } }
            """);
        var second = CreateRepo();
        WriteFile(second, "package.json", """
            { "dependencies": { "vue": "^3.4.0" } }
            """);

        var (console, _) = ReplTestHarness.CreateConsole();
        var input = new FakeReplInputSource($"cd {second}", "discover", "exit");
        var state = new ReplSessionState(first);
        var root = CliBootstrapper.BuildRootCommand();

        var exitCode = await ReplSession.RunAsync(
            input,
            new ReplSessionContext(console, new StringWriter(), ReplTestHarness.Config(root), state),
            CancellationToken.None);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);

        var secondInventory = await ReadStoredIntegrationsAsync(second);
        await Assert.That(secondInventory.Any(i => i.Identifier == "vue")).IsTrue();

        var firstInventory = await ReadStoredIntegrationsAsync(first);
        await Assert.That(firstInventory).IsEmpty();
    }

    [Test]
    public async Task Repl_WithWorkspace_DoesNotForwardItToANetworkOnlyCommand()
    {
        var repo = CreateRepo();
        var error = new StringWriter();
        var (console, _) = ReplTestHarness.CreateConsole();
        var input = new FakeReplInputSource("search npm lodash --take 0", "exit");

        await ReplSession.RunAsync(
            input, new ReplSessionContext(console, error, ReplTestHarness.Config(CliBootstrapper.BuildRootCommand()),
            new ReplSessionState(repo)), CancellationToken.None);

        await Assert.That(error.ToString().TrimEnd()).IsEqualTo("ody search npm: --take must be greater than zero.")
            .Because("--take 0 stops search before any request, and a forwarded --path would fail the parse instead");
    }

    private string CreateRepo()
    {
        var repo = TempWorkspace.Create("odyssey-repl");
        _repos.Add(repo);
        return repo.Root;
    }

    private static void WriteFile(string repo, string relativePath, string content)
    {
        var full = Path.Combine(repo, relativePath);
        var folder = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }
        File.WriteAllText(full, content);
    }

    private static async Task<IReadOnlyList<InventoryEntry>> ReadStoredIntegrationsAsync(string repo)
    {
        var workspace = new OdysseyWorkspace(repo);
        var store = new SqliteLocalStore(new SqliteWorkspaceConnection(workspace, NullLogger.Instance));
        await store.InitializeAsync(CancellationToken.None);
        return await store.ListIntegrationsAsync(CancellationToken.None);
    }
}
