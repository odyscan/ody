using System.Text.Json;
using Odyssey.ConsoleUi.Repl;
using Odyssey.OpenCli.Tests.Commands.Report;
using Odyssey.OpenCli.Tests.Repl;

namespace Odyssey.OpenCli.Tests.Commands;

public sealed class SuggestedCommandPathTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-suggested");

    public void Dispose() => _temp.Dispose();

    [Test]
    [Arguments("handoff", "`ody report show npm:zod --path {0}`")]
    [Arguments("handoff", "`ody discover --path {0} && ody scan --path {0}`")]
    [Arguments("report show npm:zod", "`ody report show --full --path {0} npm:zod`")]
    [Arguments("report list", "Show one: ody report show npm:zod --path {0}")]
    [Arguments("report show", "name a package: ody report show npm:aws-sdk --path {0}, or -i <name>; 'ody report list --path {0}' shows")]
    public async Task Command_RunWithAPath_SuggestsCommandsWithIt(string line, string suggested)
    {
        await SeedAsync(_temp.Root);
        var typed = Path.GetRelativePath(Environment.CurrentDirectory, _temp.Root).Replace('\\', '/');

        var (_, stdout, stderr) = await InvokeAsync([.. line.Split(' '), "--path", typed]);

        await Assert.That(stdout + stderr)
            .Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, suggested, typed));
    }

    [Test]
    public async Task ReportList_OnlySuppressedReports_SuggestsScanWithThePath()
    {
        await SeedAsync(_temp.Root, suppressed: true);

        var (_, stdout, _) = await InvokeAsync("report", "list", "--path", _temp.Root);

        await Assert.That(stdout).Contains($"Run 'ody scan --path {_temp.Root}'");
    }

    [Test]
    public async Task HandoffJson_RunWithAPath_ShowCommandHasIt()
    {
        await SeedAsync(_temp.Root);

        var (_, stdout, _) = await InvokeAsync("handoff", "--json", "--path", _temp.Root);

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("reports")[0].GetProperty("show").GetString())
            .IsEqualTo($"ody report show npm:zod --path {_temp.Root}");
    }

    [Test]
    public async Task Command_WithoutAWorkspaceAtThePath_SuggestsDiscoverWithIt()
    {
        var (_, _, stderr) = await InvokeAsync("report", "list", "--path", _temp.Root);

        await Assert.That(stderr).Contains($"Run 'ody discover --path {_temp.Root}' first.");
        await Assert.That(stderr).StartsWith("ody report list: ").Because("the name of the failing command is no suggestion");
    }

    [Test]
    [Arguments("report list", "Show one: report show npm:zod on this workspace (no command: {0})")]
    [Arguments("report show npm:zod", "No command for the full report: {0}.")]
    [Arguments("report show", "name a package: report show npm:aws-sdk on this workspace (no command: {0}), or -i <name>;")]
    [Arguments("handoff", "→ no command: {0}\n")]
    [Arguments("handoff", "discover and scan on this workspace (no command: {0}) replaces it.")]
    public async Task Command_PathNotSafeToPaste_SuggestsNoCommandAndSaysWhy(string line, string said)
    {
        var unsafePath = UnsafePath();
        await SeedAsync(unsafePath);

        var (_, stdout, stderr) = await InvokeAsync([.. line.Split(' '), "--path", unsafePath]);

        await Assert.That(stdout + stderr).Contains(string.Format(
            System.Globalization.CultureInfo.InvariantCulture, said, "the workspace path is not safe to paste into a shell"));
        await Assert.That(stdout + stderr).DoesNotContain("--path");
    }

    [Test]
    public async Task HandoffJson_PathNotSafeToPaste_ShowIsNull()
    {
        var unsafePath = UnsafePath();
        await SeedAsync(unsafePath);

        var (_, stdout, _) = await InvokeAsync("handoff", "--json", "--path", unsafePath);

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("reports")[0].GetProperty("show").ValueKind).IsEqualTo(JsonValueKind.Null);
    }

    [Test]
    public async Task Command_WithoutAWorkspaceAtAPathNotSafeToPaste_NamesDiscoverWithoutACommand()
    {
        var (_, _, stderr) = await InvokeAsync("report", "list", "--path", UnsafePath());

        await Assert.That(stderr).Contains(
            "Run discover on this workspace (no command: the workspace path is not safe to paste into a shell) first.");
    }

    [Test]
    [Arguments("report list", false)]
    [Arguments("report list --path {0}", true)]
    [Arguments("handoff", true)]
    public async Task Shell_SuggestsThePathOnlyWhereTheNextCommandNeedsIt(string line, bool hasPath)
    {
        await SeedAsync(_temp.Root);
        using var elsewhere = TempWorkspace.Create("odyssey-suggested-shell");
        var state = new ReplSessionState(line.Contains("{0}", StringComparison.Ordinal) ? elsewhere.Root : _temp.Root);
        var root = CliBootstrapper.BuildRootCommand(
            replLauncher: null, TestLogFolder.Path, interactive: true, shellWorkspace: () => state.WorkspacePath);
        var (console, writer) = ReplTestHarness.CreateConsole();
        var typed = line.Replace("{0}", _temp.Root, StringComparison.Ordinal);

        await ReplSession.RunAsync(
            new FakeReplInputSource(typed, "exit"),
            new ReplSessionContext(console, new StringWriter(), ReplTestHarness.Config(root), state),
            CancellationToken.None);

        await Assert.That(writer.ToString()).Contains("report show npm:zod");
        await Assert.That(writer.ToString().Contains($"report show npm:zod --path {_temp.Root}", StringComparison.Ordinal))
            .IsEqualTo(hasPath)
            .Because("the shell adds its own workspace to a line, but an agent runs the handoff's commands outside the shell");
    }

    /// <summary>A folder with a line break in its name, which no shell can take in a pasted line.</summary>
    private string UnsafePath()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip.Test("Windows allows no line break in a folder's name.");
        }

        return Directory.CreateDirectory(Path.Combine(_temp.Root, "a\nb")).FullName;
    }

    private static Task SeedAsync(string root, bool suppressed = false) =>
        ReportRows.SeedAsync(
            root, "npm", "zod", ("3.0.0", "4.0.0"), new() { Suppressed = suppressed, NewFeatures = ["Added codecs"] });

    private static Task<(int ExitCode, string Stdout, string Stderr)> InvokeAsync(params string[] args) => OdyCli.InvokeAsync(args);
}
