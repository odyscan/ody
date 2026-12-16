using Odyssey.OpenCli.Store;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class OdysseyWorkspaceTests : IDisposable
{
    private readonly string _repoRoot;

    public OdysseyWorkspaceTests()
    {
        _repoRoot = Path.Combine(Path.GetTempPath(), "odyssey-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_repoRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_repoRoot))
        {
            Directory.Delete(_repoRoot, recursive: true);
        }
    }

    [Test]
    public async Task Constructor_NullRoot_Throws()
    {
        await Assert.That(() => new OdysseyWorkspace(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Constructor_BlankRoot_Throws(string root)
    {
        await Assert.That(() => new OdysseyWorkspace(root)).Throws<ArgumentException>();
    }

    [Test]
    public async Task RepositoryRoot_Returns_AbsolutePath()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);

        await Assert.That(Path.IsPathRooted(workspace.RepositoryRoot)).IsTrue();
        await Assert.That(workspace.RepositoryRoot).IsEqualTo(Path.GetFullPath(_repoRoot));
    }

    [Test]
    public async Task WorkspaceDirectory_IsRepoRootSlashDotOdyssey()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);

        await Assert.That(workspace.WorkspaceDirectory)
            .IsEqualTo(Path.Combine(workspace.RepositoryRoot, ".ody"));
    }

    [Test]
    public async Task DatabasePath_IsInsideWorkspace()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);

        await Assert.That(workspace.DatabasePath)
            .IsEqualTo(Path.Combine(workspace.WorkspaceDirectory, "ody.db"));
    }

    [Test]
    public async Task EnsureCreated_CreatesTheWorkspaceDirectory()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);

        workspace.EnsureCreated();

        await Assert.That(Directory.Exists(workspace.WorkspaceDirectory)).IsTrue();
    }

    [Test]
    public async Task EnsureCreated_KeepsTheWorkspaceOutOfGit()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);

        workspace.EnsureCreated();

        await Assert.That(File.ReadAllText(Path.Combine(workspace.WorkspaceDirectory, ".gitignore")).Trim())
            .IsEqualTo("*");
    }

    [Test]
    public async Task EnsureCreated_ExistingGitignore_IsLeftAsTheUserMadeIt()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);
        Directory.CreateDirectory(workspace.WorkspaceDirectory);
        var gitignore = Path.Combine(workspace.WorkspaceDirectory, ".gitignore");
        File.WriteAllText(gitignore, "logs/");

        workspace.EnsureCreated();

        await Assert.That(File.ReadAllText(gitignore)).IsEqualTo("logs/");
    }

    [Test]
    public async Task EnsureCreated_LinkedWorkspace_WritesNoGitignoreThroughTheLink()
    {
        var elsewhere = Directory.CreateDirectory(Path.Combine(_repoRoot, "elsewhere")).FullName;
        var workspace = new OdysseyWorkspace(_repoRoot);
        Directory.CreateSymbolicLink(workspace.WorkspaceDirectory, elsewhere);

        workspace.EnsureCreated();

        await Assert.That(File.Exists(Path.Combine(elsewhere, ".gitignore"))).IsFalse()
            .Because("a cloned repository can point .ody at another checkout, which a '*' would hide from git");
    }

    [Test]
    public async Task EnsureCreated_IsIdempotent()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);

        workspace.EnsureCreated();
        workspace.EnsureCreated();

        await Assert.That(Directory.Exists(workspace.WorkspaceDirectory)).IsTrue();
    }

    [Test]
    public async Task EnsureCreated_DoesNotTouchTheDatabaseFile()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);

        workspace.EnsureCreated();

        await Assert.That(File.Exists(workspace.DatabasePath)).IsFalse();
    }

    [Test]
    public async Task Exists_NoWorkspaceDirectory_IsFalse()
    {
        await Assert.That(new OdysseyWorkspace(_repoRoot).Exists).IsFalse();
    }

    [Test]
    public async Task Exists_WorkspaceDirectoryWithoutDatabase_IsTrue()
    {
        var workspace = new OdysseyWorkspace(_repoRoot);
        workspace.EnsureCreated();

        await Assert.That(workspace.Exists).IsTrue()
            .Because("a missing or unreadable database is the store's to report, not a reason to read the folder as "
                + "never discovered");
    }
}
