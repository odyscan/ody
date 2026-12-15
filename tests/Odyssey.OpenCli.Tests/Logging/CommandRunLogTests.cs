using Odyssey.OpenCli.Logging;

namespace Odyssey.OpenCli.Tests.Logging;

public sealed class CommandRunLogTests : IDisposable
{
    private readonly TempWorkspace _repo = TempWorkspace.Create("odyssey-run-log");

    public void Dispose() => _repo.Dispose();

    private string WorkspaceLogs => Path.Combine(_repo.Workspace.WorkspaceDirectory, RunLogFolder.FolderName);

    [Test]
    public async Task Command_LoggedAWarning_EndsWithOneLinePointingToTheFile()
    {
        _repo.Workspace.EnsureCreated();

        var (_, _, stderr) = await OdyCli.InvokeAsync("track", "--path", _repo.Root);

        var file = Directory.GetFiles(WorkspaceLogs).Single();
        await Assert.That(File.ReadAllText(file)).Contains("rejected: no scope given");
        await Assert.That(stderr).DoesNotContain("rejected: no scope given")
            .Because("the console shows results; the log stays in the file");
        await Assert.That(stderr.TrimEnd().Split('\n')[^1]).IsEqualTo($"1 warning → {file}");
    }

    [Test]
    public async Task Command_Verbose_AlsoWritesTheLogToStderr()
    {
        _repo.Workspace.EnsureCreated();

        var (_, _, stderr) = await OdyCli.InvokeAsync("track", "--path", _repo.Root, "--verbose");

        await Assert.That(stderr).Contains("rejected: no scope given");
    }

    [Test]
    public async Task Command_NoWorkspace_LeavesTheFolderWithoutOne()
    {
        await OdyCli.InvokeAsync("report", "list", "--path", _repo.Root);

        await Assert.That(_repo.Workspace.Exists).IsFalse()
            .Because("a folder made for the log would make the next command think discover ran");
    }
}
