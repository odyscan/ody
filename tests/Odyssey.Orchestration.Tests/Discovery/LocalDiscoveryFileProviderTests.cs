using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Extensions.Logging.Abstractions;
using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;
using Odyssey.Orchestration.Discovery.Providers;
using TUnit.Assertions.Enums;

namespace Odyssey.Orchestration.Discovery.Tests;

public sealed class LocalDiscoveryFileProviderTests
{
    private static ManifestFilter FilterBuiltPerUse => ManifestFilter.From(
    [
        new FakePatternProvider(
            exactFileNames: ["package.json", "dotnet-tools.json"],
            extensions: [".csproj"],
            allowedDotDirectories: [".config"])
    ], []);

    [Test]
    public async Task EnumerateFilesAsync_PatternScoped_ReturnsOnlyManifestsAsRelativeForwardSlashPaths()
    {
        using var repo = new TempRepo();
        repo.Write("src/App.csproj", "<Project/>");
        repo.Write("package.json", "{}");
        repo.Write("README.md", "# readme");
        repo.Write(".config/dotnet-tools.json", "{}");
        repo.Write(".git/config", "[core]");
        repo.Write("node_modules/pkg/package.json", "{}");
        repo.Write("bin/Generated.csproj", "<Project/>");

        var provider = Create(repo);
        var files = await provider.EnumerateFilesAsync();

        await Assert.That(files).IsEquivalentTo(
            [".config/dotnet-tools.json", "package.json", "src/App.csproj"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task EnumerateFilesAsync_PatternScoped_SkipsCanonicalExcludedDirectories()
    {
        using var repo = new TempRepo();
        repo.Write("src/App.csproj", "<Project/>");
        repo.Write("packages/web/App.csproj", "<Project/>");
        repo.Write("dist/Bundled.csproj", "<Project/>");
        repo.Write("migrations/Legacy.csproj", "<Project/>");
        repo.Write(".github/workflows/Build.csproj", "<Project/>");

        var provider = Create(repo);
        var files = await provider.EnumerateFilesAsync();

        await Assert.That(files).IsEquivalentTo(["packages/web/App.csproj", "src/App.csproj"])
            .Because("\"packages\" is the npm, pnpm and yarn workspace root; NuGet treats it as restore output and skips it later");
    }

    [Test]
    public async Task ReadAllTextAsync_CachesContent_SoAFileIsReadFromDiskOnce()
    {
        using var repo = new TempRepo();
        var path = repo.Write("src/App.csproj", "original");

        var provider = Create(repo);

        var first = await provider.ReadAllTextAsync("src/App.csproj");
        await File.WriteAllTextAsync(path, "changed-on-disk");
        var second = await provider.ReadAllTextAsync("src/App.csproj");

        await Assert.That(first).IsEqualTo("original");
        await Assert.That(second).IsEqualTo("original");
    }

    [Test]
    public async Task ReadAllTextAsync_CacheFull_ReadsFromDiskAgain()
    {
        using var repo = new TempRepo();
        var path = repo.Write("src/App.csproj", "original");

        var originalInUtf16Bytes = "original".Length * sizeof(char);
        var provider = Create(repo, maxCachedBytes: originalInUtf16Bytes);

        var first = await provider.ReadAllTextAsync("src/App.csproj");
        await File.WriteAllTextAsync(path, "changed-on-disk");
        var second = await provider.ReadAllTextAsync("src/App.csproj");

        await Assert.That(first).IsEqualTo("original");
        await Assert.That(second).IsEqualTo("changed-on-disk");
    }

    [Test]
    public async Task ReadAllTextAsync_CancelledToken_ThrowsEvenWhenCached()
    {
        using var repo = new TempRepo();
        repo.Write("package.json", "{}");
        var provider = Create(repo);
        await provider.ReadAllTextAsync("package.json");

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(async () => await provider.ReadAllTextAsync("package.json", cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task GetRelativePath_RelativeKey_IsReturnedUnchanged()
    {
        using var repo = new TempRepo();

        await Assert.That(Create(repo).GetRelativePath("src/App.csproj")).IsEqualTo("src/App.csproj");
    }

    [Test]
    public async Task GetRelativePath_AbsoluteKeyUnderTheRoot_IsMadeRelative()
    {
        using var repo = new TempRepo();
        var absolute = Path.Combine(repo.Root, "src", "App.csproj");

        await Assert.That(Create(repo).GetRelativePath(absolute)).IsEqualTo(Path.Combine("src", "App.csproj"));
    }

    [Test]
    public async Task GetRelativePath_RootThatCannotBeABase_ReturnsTheKeyAndWarns()
    {
        var logger = new CapturingLogger<LocalDiscoveryFileProvider>();
        var absolute = Path.Combine(Path.GetTempPath(), "App.csproj");

        var relative = new LocalDiscoveryFileProvider(string.Empty, FilterBuiltPerUse, logger).GetRelativePath(absolute);

        await Assert.That(relative).IsEqualTo(absolute);
        await Assert.That(logger.Warnings.Any()).IsTrue();
    }

    [Test]
    public async Task ReadAllTextAsync_FaultedRead_IsNotMemoizedSoALaterReadRetries()
    {
        using var repo = new TempRepo();
        var provider = Create(repo);

        await Assert.That(async () => await provider.ReadAllTextAsync("src/App.csproj")).Throws<Exception>();

        repo.Write("src/App.csproj", "now-present");
        var content = await provider.ReadAllTextAsync("src/App.csproj");

        await Assert.That(content).IsEqualTo("now-present").Because("a later read retries from disk rather than replaying the fault");
    }

    /// <summary>The real cap costs nothing here: WriteOfLength extends the file without writing it.</summary>
    [Test]
    public async Task ReadAllTextAsync_ManifestPastTheSizeBound_ThrowsRatherThanMaterializingIt()
    {
        using var repo = new TempRepo();
        repo.WriteOfLength("package.json", ManifestBounds.MaxBytes + 1);

        var provider = Create(repo);

        await Assert.That(async () => await provider.ReadAllTextAsync("package.json")).Throws<InvalidOperationException>()
            .Because("the depth cap does not cover size, so the file must be refused before it is read");
    }

    /// <summary>A small injected cap, as this case reads the file: at the real cap that is a 32 MiB write.</summary>
    [Test]
    public async Task ReadAllTextAsync_ManifestAtTheSizeBound_IsStillRead()
    {
        using var repo = new TempRepo();
        repo.Write("package.json", new string('x', 64));

        var provider = Create(repo, maxBytes: 64);
        var content = await provider.ReadAllTextAsync("package.json");

        await Assert.That(content.Length).IsEqualTo(64);
    }

    [Test]
    public async Task ReadAllTextAsync_ManifestOneByteOverTheInjectedBound_Throws()
    {
        using var repo = new TempRepo();
        repo.Write("package.json", new string('x', 65));

        var provider = Create(repo, maxBytes: 64);

        await Assert.That(async () => await provider.ReadAllTextAsync("package.json")).Throws<InvalidOperationException>()
            .Because("the injected cap must refuse on the same boundary as the real one, or the at-the-bound test proves nothing");
    }

    [Test]
    public async Task EnumerateFilesAsync_CancelledToken_StopsWalking()
    {
        using var repo = new TempRepo();
        repo.Write("package.json", "{}");

        var provider = Create(repo);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(async () => await provider.EnumerateFilesAsync(cts.Token))
            .Throws<OperationCanceledException>()
            .Because("a hostile repository can make the walk long");
    }

    [Test]
    public async Task EnumerateFilesAsync_ReparsePointOutOfTheRepository_IsNotFollowed()
    {
        using var outsideDisposedAfterTheJunction = new TempRepo();
        outsideDisposedAfterTheJunction.Write("package.json", """{ "name": "not-in-the-repo" }""");

        using var repo = new TempRepo();
        repo.Write("src/package.json", """{ "name": "in-the-repo" }""");
        repo.Link("escape", outsideDisposedAfterTheJunction.Root);

        var logger = new CapturingLogger<LocalDiscoveryFileProvider>();
        var provider = new LocalDiscoveryFileProvider(repo.Root, FilterBuiltPerUse, logger);
        var files = await provider.EnumerateFilesAsync();

        await Assert.That(files).IsEquivalentTo(["src/package.json"])
            .Because("the real manifest shows the walk ran and would have reported the one behind the link");
        await Assert.That(logger.Warnings.Any(w => w.Contains("reparse point"))).IsTrue()
            .Because("real repositories plant none, and debug is filtered out by default");
    }

    [Test]
    public async Task EnumerateFilesAsync_FileReparsePointOutOfTheRepository_IsNotFollowed()
    {
        using var outside = new TempRepo();
        var secret = outside.Write("secret.json", """{ "dependencies": { "leaked": "1.0.0" } }""");

        using var repo = new TempRepo();
        repo.Write("src/package.json", """{ "name": "in-the-repo" }""");

        if (!repo.TryLinkFile("package.json", secret))
        {
            Skip.Test("Creating a file symbolic link needs SeCreateSymbolicLinkPrivilege (elevation or Developer Mode).");
        }

        var provider = Create(repo);
        var files = await provider.EnumerateFilesAsync();

        await Assert.That(files).IsEquivalentTo(["src/package.json"])
            .Because("git stores symlinks, so a hostile repository can ship package.json as a link to a credential file; "
                + "the real manifest shows the walk ran");
    }

    /// <summary>60 levels stays under the Windows path limit and still checks deep nesting.</summary>
    [Test]
    public async Task EnumerateFilesAsync_DeeplyNestedTree_DoesNotRecurse()
    {
        using var repo = new TempRepo();
        var deep = string.Join('/', Enumerable.Repeat("d", 60));
        repo.Write(deep + "/package.json", "{}");

        var provider = Create(repo);
        var files = await provider.EnumerateFilesAsync();

        await Assert.That(files).IsEquivalentTo([deep + "/package.json"])
            .Because("an untrusted tree can be any depth, and no catch block stops a stack overflow");
    }

    [Test]
    public async Task EnumerateFilesAsync_ReparsePointCycle_Terminates()
    {
        using var repo = new TempRepo();
        repo.Write("package.json", "{}");
        repo.Link("loop", repo.Root);

        var provider = Create(repo);
        var files = await provider.EnumerateFilesAsync();

        await Assert.That(files).IsEquivalentTo(["package.json"])
            .Because("a followed cycle would recurse until the stack gives out, so returning at all is the check");
    }

    /// <summary>The only test that reaches the walk's catch-and-log guard on the listing calls.</summary>
    [Test]
    public async Task EnumerateFilesAsync_ContinuesPastUnreadableDirectory_ReturnsSiblingsAndLogsWarning()
    {
        using var repo = new TempRepo();
        repo.Write("package.json", "{}");
        var lockedDir = Path.Combine(repo.Root, "locked");
        Directory.CreateDirectory(lockedDir);
        File.WriteAllText(Path.Combine(lockedDir, "package.json"), "{}");

        var logger = new CapturingLogger<LocalDiscoveryFileProvider>();
        using var denied = new DeniedDirectory(lockedDir);

        var provider = new LocalDiscoveryFileProvider(repo.Root, FilterBuiltPerUse, logger);
        var files = await provider.EnumerateFilesAsync();

        await Assert.That(files).Contains("package.json").Because("one skipped directory never aborts the walk");

        if (denied.IsEnforced)
        {
            await Assert.That(files).DoesNotContain("locked/package.json");
            await Assert.That(logger.Warnings.Any()).IsTrue();
        }
    }

    [Test]
    public async Task EnumerateFilesAsync_MissingRoot_LogsWarningAndReturnsEmptyWithoutThrowing()
    {
        var missingRoot = Path.Combine(Path.GetTempPath(), "ody-missing-" + Guid.NewGuid().ToString("N"));
        var logger = new CapturingLogger<LocalDiscoveryFileProvider>();

        var files = await new LocalDiscoveryFileProvider(missingRoot, FilterBuiltPerUse, logger).EnumerateFilesAsync();

        await Assert.That(files).IsEmpty();
        await Assert.That(logger.Warnings.Any()).IsTrue();
    }

    [Test]
    public async Task EnumerateFilesAsync_DegenerateRoot_LogsWarningAndReturnsEmptyWithoutThrowing()
    {
        var logger = new CapturingLogger<LocalDiscoveryFileProvider>();

        var files = await new LocalDiscoveryFileProvider(string.Empty, FilterBuiltPerUse, logger).EnumerateFilesAsync();

        await Assert.That(files).IsEmpty().Because("an empty root would make the listing calls throw");
        await Assert.That(logger.Warnings.Any()).IsTrue();
    }

    [Test]
    public async Task EnumerateFilesAsync_RootIsAFileNotADirectory_LogsWarningAndReturnsEmpty()
    {
        using var repo = new TempRepo();
        var filePath = repo.Write("not-a-directory.txt", "content");
        var logger = new CapturingLogger<LocalDiscoveryFileProvider>();

        var files = await new LocalDiscoveryFileProvider(filePath, FilterBuiltPerUse, logger).EnumerateFilesAsync();

        await Assert.That(files).IsEmpty();
        await Assert.That(logger.Warnings.Any()).IsTrue();
    }

    /// <summary>
    /// Denies read access to a directory until disposed. Root can bypass the deny, so
    /// <see cref="IsEnforced"/> says whether it took effect.
    /// </summary>
    private sealed class DeniedDirectory : IDisposable
    {
        private readonly string _path;

        public bool IsEnforced { get; }

        public DeniedDirectory(string path)
        {
            _path = path;
            IsEnforced = TryDeny() && !CanList();
        }

        private bool TryDeny()
        {
            try
            {
                if (OperatingSystem.IsWindows())
                    DenyWindows();
                else
                    File.SetUnixFileMode(_path, UnixFileMode.None);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool CanList()
        {
            try { Directory.GetFileSystemEntries(_path); return true; }
            catch { return false; }
        }

        [SupportedOSPlatform("windows")]
        private void DenyWindows()
        {
            var dir = new DirectoryInfo(_path);
            var security = dir.GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User!,
                FileSystemRights.ListDirectory | FileSystemRights.ReadData,
                AccessControlType.Deny));
            dir.SetAccessControl(security);
        }

        [SupportedOSPlatform("windows")]
        private void RestoreWindows()
        {
            var dir = new DirectoryInfo(_path);
            var security = dir.GetAccessControl();
            security.RemoveAccessRule(new FileSystemAccessRule(
                WindowsIdentity.GetCurrent().User!,
                FileSystemRights.ListDirectory | FileSystemRights.ReadData,
                AccessControlType.Deny));
            dir.SetAccessControl(security);
        }

        public void Dispose()
        {
            try
            {
                if (OperatingSystem.IsWindows())
                    RestoreWindows();
                else
                    File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            catch
            {
            }
        }
    }

    private static LocalDiscoveryFileProvider Create(
        TempRepo repo, int maxBytes = ManifestBounds.MaxBytes, long maxCachedBytes = LocalDiscoveryFileProvider.DefaultMaxCachedBytes)
        => new(repo.Root, FilterBuiltPerUse, NullLogger<LocalDiscoveryFileProvider>.Instance, maxBytes, maxCachedBytes);
}
