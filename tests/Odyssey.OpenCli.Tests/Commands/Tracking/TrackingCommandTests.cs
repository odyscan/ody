using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Commands.Tracking;

public sealed class TrackingCommandTests : IDisposable
{
    private readonly TempWorkspace _temp;
    private readonly string _repoRoot;
    private readonly OdysseyWorkspace _workspace;
    private readonly SqliteLocalStore _store;

    public TrackingCommandTests()
    {
        _temp = TempWorkspace.Create("odyssey-track-cmd");
        _repoRoot = _temp.Root;
        _workspace = _temp.Workspace;
        _store = new SqliteLocalStore(new SqliteWorkspaceConnection(_workspace, NullLogger.Instance));
    }

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task Untrack_ByName_StopsScanningMatchingIntegration()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("untrack", "--path", _repoRoot, "--name", "Serilog");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That((await ReadIntegrationsAsync()).Single().IsTracked).IsFalse();
    }

    [Test]
    public async Task Track_ByName_ResumesScanningMatchingIntegration()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: false);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("track", "--path", _repoRoot, "--name", "Serilog");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That((await ReadIntegrationsAsync()).Single().IsTracked).IsTrue();
    }

    [Test]
    public async Task Track_RepeatedIdentifier_TracksWhatEitherPatternMatches()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: false);
        await SeedIntegrationAsync("nuget", "Polly", tracked: false);
        await SeedIntegrationAsync("nuget", "Dapper", tracked: false);

        var (exitCode, _, _) = await OdyCli.InvokeAsync(
            "track", "--path", _repoRoot, "--identifier", "Serilog", "--identifier", "Polly");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var tracked = (await ReadIntegrationsAsync()).Where(i => i.IsTracked).Select(i => i.Identifier);
        await Assert.That(tracked).IsEquivalentTo(["Serilog", "Polly"]);
    }

    /// <summary>
    /// The handler's "changed" line is Information. The console logger writes to the process stderr, not the
    /// invocation's, and drains when the host is disposed.
    /// </summary>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [NotInParallel(nameof(Console))]
    public async Task Track_VerboseFlag_DecidesTheConsoleLogFloor(bool verbose)
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: false);
        var originalError = Console.Error;
        using var processStderr = new StringWriter();
#pragma warning disable TUnit0055
        Console.SetError(processStderr);
        try
        {
            string[] args = ["track", "--path", _repoRoot, "--name", "Serilog"];
            var (exitCode, _, _) = await OdyCli.InvokeAsync(verbose ? [.. args, "--verbose"] : args);

            await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        }
        finally
        {
            Console.SetError(originalError);
        }
#pragma warning restore TUnit0055

        await Assert.That(processStderr.ToString().Contains("changed 1 integration(s)", StringComparison.Ordinal)).IsEqualTo(verbose);
    }

    [Test]
    public async Task Untrack_WithoutScope_ReturnsInvalidUsage()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);

        var (exitCode, _, stderr) = await OdyCli.InvokeAsync("untrack", "--path", _repoRoot);

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("--identifier");
        await Assert.That((await ReadIntegrationsAsync()).Single().IsTracked).IsTrue();
    }

    [Test]
    public async Task Untrack_NameGlob_AffectsOnlyMatchingIntegrations()
    {
        await SeedIntegrationAsync("nuget", "Microsoft.Extensions.Http", tracked: true);
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);

        var (exitCode, _, _) = await OdyCli.InvokeAsync(
            "untrack", "--path", _repoRoot, "--name", "Microsoft.*");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadIntegrationsAsync();
        await Assert.That(integrations.Single(i => i.Identifier == "Microsoft.Extensions.Http").IsTracked).IsFalse();
        await Assert.That(integrations.Single(i => i.Identifier == "Serilog").IsTracked).IsTrue();
    }

    [Test]
    public async Task Untrack_WithEcosystem_DisambiguatesSameNameAcrossEcosystems()
    {
        await SeedIntegrationAsync("nuget", "shared", tracked: true);
        await SeedIntegrationAsync("npm", "shared", tracked: true);

        var (exitCode, _, _) = await OdyCli.InvokeAsync(
            "untrack", "--path", _repoRoot, "--name", "shared", "--ecosystem", "npm");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        var integrations = await ReadIntegrationsAsync();
        await Assert.That(integrations.Single(i => i.Ecosystem == "npm").IsTracked).IsFalse();
        await Assert.That(integrations.Single(i => i.Ecosystem == "nuget").IsTracked).IsTrue();
    }

    [Test]
    public async Task Untrack_UnknownEcosystem_ReturnsInvalidUsage()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);

        var (exitCode, _, stderr) = await OdyCli.InvokeAsync(
            "untrack", "--path", _repoRoot, "--name", "Serilog", "--ecosystem", "pipy");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("pipy");
    }

    [Test]
    public async Task Untrack_JsonFlag_EmitsExpectedShape()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);

        var (exitCode, stdout, _) = await OdyCli.InvokeAsync(
            "untrack", "--path", _repoRoot, "--name", "Serilog", "--json");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("untrack");
        await Assert.That(root.GetProperty("changed").GetInt32()).IsEqualTo(1);
    }

    [Test]
    public async Task Untrack_BlankName_ReturnsInvalidUsageWithClearMessage()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);

        var (exitCode, _, stderr) = await OdyCli.InvokeAsync("untrack", "--path", _repoRoot, "--name", "   ");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(stderr).Contains("--identifier cannot be blank");
        await Assert.That((await ReadIntegrationsAsync()).Single().IsTracked).IsTrue();
    }

    [Test]
    public async Task Untrack_BlankEcosystemToken_IsIgnored()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);

        var (exitCode, _, _) = await OdyCli.InvokeAsync(
            "untrack", "--path", _repoRoot, "--name", "Serilog", "--ecosystem", "");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That((await ReadIntegrationsAsync()).Single().IsTracked).IsFalse();
    }

    [Test]
    public async Task Untrack_NameStar_FlipsEveryIntegration()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: true);
        await SeedIntegrationAsync("npm", "react", tracked: true);

        var (exitCode, _, _) = await OdyCli.InvokeAsync("untrack", "--path", _repoRoot, "--name", "*");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        await Assert.That((await ReadIntegrationsAsync()).All(i => !i.IsTracked)).IsTrue();
    }

    [Test]
    public async Task Track_JsonFlag_EmitsTrackCommandShape()
    {
        await SeedIntegrationAsync("nuget", "Serilog", tracked: false);

        var (exitCode, stdout, _) = await OdyCli.InvokeAsync(
            "track", "--path", _repoRoot, "--name", "Serilog", "--json");

        await Assert.That(exitCode).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("track");
        await Assert.That(root.GetProperty("tracked").GetBoolean()).IsTrue();
        await Assert.That(root.GetProperty("changed").GetInt32()).IsEqualTo(1);
    }

    private async Task SeedIntegrationAsync(string ecosystem, string name, bool tracked)
    {
        await _store.InitializeAsync(CancellationToken.None);
        await _store.UpsertIntegrationAsync(new InventoryEntry
        {
            Ecosystem = ecosystem,
            Identifier = name,
            ResolvedVersion = "1.0.0",
            DiscoveredAt = DateTime.UtcNow.AddDays(-1),
            UpdatedAt = DateTime.UtcNow.AddDays(-1),
            IsTracked = tracked,
        }, CancellationToken.None);
    }

    private async Task<IReadOnlyList<InventoryEntry>> ReadIntegrationsAsync()
    {
        await _store.InitializeAsync(CancellationToken.None);
        return await _store.ListIntegrationsAsync(CancellationToken.None);
    }
}
