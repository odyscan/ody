using Odyssey.Abstractions.Discovery;
using Odyssey.Tests.Common;
using TUnit.Assertions.Enums;

namespace Odyssey.Abstractions.Tests.Discovery;

public sealed class ConfigFileWalkTests
{
    [Test]
    public async Task UserConfigDirectory_AnInjectedDirectory_WinsOverTheEnvironment()
    {
        using var variable = new EnvironmentVariable("/from-env");

        await Assert.That(ConfigFileWalk.UserConfigDirectory("/injected", variable.Name)).IsEqualTo("/injected");
    }

    [Test]
    public async Task UserConfigDirectory_WithNothingInjected_TakesTheFirstVariableThatIsSet()
    {
        using var unset = new EnvironmentVariable(null);
        using var first = new EnvironmentVariable("/first");
        using var second = new EnvironmentVariable("/second");

        await Assert.That(ConfigFileWalk.UserConfigDirectory(null, unset.Name, first.Name, second.Name))
            .IsEqualTo("/first");
    }

    [Test]
    public async Task UserConfigDirectory_WithNothingInjectedOrSet_IsNull()
    {
        using var unset = new EnvironmentVariable(null);

        await Assert.That(ConfigFileWalk.UserConfigDirectory(null, unset.Name)).IsNull();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task ExistingPathsUnder_WithNoDirectory_FindsNothing(string? directory)
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string> { ["/.npmrc"] = "registry=x" });

        await Assert.That(fileSystem.ExistingPathsUnder(directory, [".npmrc"])).IsEmpty()
            .Because("without the guard, \"\" would turn the relative paths into paths at the filesystem root");
    }

    [Test]
    public async Task EnumerateConfigContentsUpward_ReadsEachFoundFile_NearestFirst()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            ["repo/.npmrc"] = "near",
            [".npmrc"] = "far",
        });

        await Assert.That(fileSystem.EnumerateConfigContentsUpward("repo", [".npmrc"]))
            .IsEquivalentTo(["near", "far"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task EnumerateConfigPathsUpward_FromAnAbsolutePath_StopsAtTheRoot()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            ["/a/b/.npmrc"] = "near",
            ["/a/.npmrc"] = "middle",
            ["/.npmrc"] = "root",
            [".npmrc"] = "working directory",
        });

        await Assert.That(fileSystem.EnumerateConfigPathsUpward("/a/b", [".npmrc"]))
            .IsEquivalentTo(["/a/b/.npmrc", "/a/.npmrc", "/.npmrc"], CollectionOrdering.Matching)
            .Because("the relative \".npmrc\" stands for a file in the working directory, which an absolute walk must not read");
    }

    [Test]
    [Arguments("/")]
    [Arguments("//")]
    public async Task EnumerateConfigPathsUpward_FromTheRoot_WalksOnlyTheRoot(string root)
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            ["/.npmrc"] = "root",
            [".npmrc"] = "working directory",
        });

        await Assert.That(fileSystem.EnumerateConfigPathsUpward(root, [".npmrc"])).IsEquivalentTo(["/.npmrc"]);
    }

    [Test]
    [Arguments("")]
    [Arguments(".")]
    public async Task EnumerateConfigPathsUpward_FromTheWorkingDirectory_FindsItsFile(string repoRoot)
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string> { [".npmrc"] = "x" });

        await Assert.That(fileSystem.EnumerateConfigPathsUpward(repoRoot, [".npmrc"])).IsEquivalentTo([".npmrc"]);
    }

    [Test]
    public async Task EnumerateConfigPathsUpward_FromARelativePath_EndsAtTheWorkingDirectory()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string>
        {
            ["subdir/.npmrc"] = "near",
            [".npmrc"] = "far",
        });

        await Assert.That(fileSystem.EnumerateConfigPathsUpward("subdir", [".npmrc"]))
            .IsEquivalentTo(["subdir/.npmrc", ".npmrc"], CollectionOrdering.Matching);
    }

    /// <summary>Uses a name no other test uses, since the environment is shared by the whole process.</summary>
    private sealed class EnvironmentVariable : IDisposable
    {
        public EnvironmentVariable(string? value)
        {
            Environment.SetEnvironmentVariable(Name, value);
        }

        public string Name { get; } = "ODYSSEY_CONFIG_WALK_TEST_" + Guid.NewGuid().ToString("N");

        public void Dispose() => Environment.SetEnvironmentVariable(Name, null);
    }
}
