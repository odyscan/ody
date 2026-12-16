using Odyssey.OpenCli.Logging;

namespace Odyssey.OpenCli.Tests.Logging;

public sealed class RunLogFolderTests : IDisposable
{
    private const string UserFolder = "/home/someone/.ody/logs";

    private readonly TempWorkspace _repo = TempWorkspace.Create("odyssey-run-log-folder");

    public void Dispose() => _repo.Dispose();

    private string Elsewhere => Directory.CreateDirectory(Path.Combine(_repo.Root, "elsewhere")).FullName;

    [Test]
    public async Task For_Workspace_IsItsLogsFolder()
    {
        _repo.Workspace.EnsureCreated();

        await Assert.That(RunLogFolder.For(_repo.Root, UserFolder))
            .IsEqualTo(Path.Combine(_repo.Workspace.WorkspaceDirectory, RunLogFolder.FolderName));
    }

    [Test]
    public async Task For_NoWorkspace_IsTheUsersFolder()
    {
        await Assert.That(RunLogFolder.For(_repo.Root, UserFolder)).IsEqualTo(UserFolder);
    }

    [Test]
    public async Task For_LinkedWorkspace_IsTheUsersFolder()
    {
        Directory.CreateSymbolicLink(_repo.Workspace.WorkspaceDirectory, Elsewhere);

        await Assert.That(RunLogFolder.For(_repo.Root, UserFolder)).IsEqualTo(UserFolder)
            .Because("a cloned repository can point .ody anywhere, and pruning deletes files there");
    }

    [Test]
    public async Task For_LinkedLogsFolder_IsTheUsersFolder()
    {
        _repo.Workspace.EnsureCreated();
        Directory.CreateSymbolicLink(Path.Combine(_repo.Workspace.WorkspaceDirectory, RunLogFolder.FolderName), Elsewhere);

        await Assert.That(RunLogFolder.For(_repo.Root, UserFolder)).IsEqualTo(UserFolder);
    }
}
