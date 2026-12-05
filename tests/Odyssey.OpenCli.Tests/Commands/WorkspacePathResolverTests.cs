using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.OpenCli.Commands;

namespace Odyssey.OpenCli.Tests.Commands;

/// <summary>Not parallel: some tests set <see cref="Environment.CurrentDirectory"/>, which is process-wide.</summary>
[NotInParallel]
public sealed class WorkspacePathResolverTests : IDisposable
{
    private readonly string _existingDir;
    private readonly string _originalCwd;

    public WorkspacePathResolverTests()
    {
        _existingDir = Path.Combine(Path.GetTempPath(), "odyssey-resolver-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_existingDir);
        _originalCwd = Environment.CurrentDirectory;
    }

    public void Dispose()
    {
        Environment.CurrentDirectory = _originalCwd;
        if (Directory.Exists(_existingDir))
        {
            Directory.Delete(_existingDir, recursive: true);
        }
    }

    [Test]
    public async Task TryResolve_ExistingPath_ReturnsTrueAndFullPath()
    {
        var ok = WorkspacePathResolver.TryResolve("discover", _existingDir, NullLogger.Instance, out var resolved, out var problem);

        await Assert.That(ok).IsTrue();
        await Assert.That(resolved).IsEqualTo(Path.GetFullPath(_existingDir));
        await Assert.That(problem).IsEmpty();
    }

    [Test]
    public async Task TryResolve_BlankInput_DefaultsToCurrentDirectory()
    {
        Environment.CurrentDirectory = _existingDir;
        var ok = WorkspacePathResolver.TryResolve("discover", "   ", NullLogger.Instance, out var resolved, out _);

        await Assert.That(ok).IsTrue();
        await Assert.That(resolved).IsEqualTo(Path.GetFullPath(_existingDir));
    }

    [Test]
    public async Task TryResolve_NullInput_DefaultsToCurrentDirectory()
    {
        Environment.CurrentDirectory = _existingDir;
        var ok = WorkspacePathResolver.TryResolve("discover", null, NullLogger.Instance, out var resolved, out _);

        await Assert.That(ok).IsTrue();
        await Assert.That(resolved).IsEqualTo(Path.GetFullPath(_existingDir));
    }

    [Test]
    public async Task TryResolve_MissingPath_ReturnsFalseAndNamesThePath()
    {
        var missing = Path.Combine(Path.GetTempPath(), "odyssey-resolver-missing-" + Guid.NewGuid().ToString("N"));
        var ok = WorkspacePathResolver.TryResolve("discover", missing, NullLogger.Instance, out var resolved, out var problem);

        await Assert.That(ok).IsFalse();
        await Assert.That(resolved).IsEqualTo(string.Empty);
        await Assert.That(problem).IsEqualTo($"path '{missing}' does not exist or is not a directory.");
    }

    [Test]
    public async Task TryResolve_BlankCommandName_Throws()
    {
        await Assert.That(() =>
                WorkspacePathResolver.TryResolve(" ", _existingDir, NullLogger.Instance, out _, out _))
            .Throws<ArgumentException>();
    }
}
