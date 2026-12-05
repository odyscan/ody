using Odyssey.Tests.Common;

namespace Odyssey.Abstractions.Tests.Discovery;

/// <summary>
/// Pins the fake's path rules. Trimming leading dots would silently hide <c>.npmrc</c> from the code under test.
/// </summary>
public sealed class FakeFileSystemTests
{
    [Test]
    public async Task FileExists_ForADotfile_DoesNotStripTheLeadingDot()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string> { [".npmrc"] = "registry=x" });

        await Assert.That(fileSystem.FileExists(".npmrc")).IsTrue();
    }

    [Test]
    public async Task FileExists_ForADottedDirectory_DoesNotStripTheLeadingDot()
    {
        var fileSystem = new FakeFileSystem(
            new Dictionary<string, string> { [".nuget/NuGet.Config"] = "<configuration />" });

        await Assert.That(fileSystem.FileExists(".nuget/NuGet.Config")).IsTrue();
    }

    [Test]
    public async Task FileExists_WithACurrentDirectoryPrefixOnEitherSide_StillMatches()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string> { ["./repo/.npmrc"] = "registry=x" });

        await Assert.That(fileSystem.FileExists("repo/.npmrc")).IsTrue();
        await Assert.That(fileSystem.FileExists("./repo/.npmrc")).IsTrue();
    }

    [Test]
    public async Task FileExists_WithBackslashesOnEitherSide_StillMatches()
    {
        var fileSystem = new FakeFileSystem(new Dictionary<string, string> { [@"repo\.nuget\NuGet.Config"] = "x" });

        await Assert.That(fileSystem.FileExists("repo/.nuget/NuGet.Config")).IsTrue();
    }

    [Test]
    public async Task ReadAllText_ForAnUnreadableFileSeededWithADifferentSpelling_StillThrows()
    {
        var fileSystem = new FakeFileSystem(
            new Dictionary<string, string> { ["repo/.npmrc"] = "registry=x" },
            new HashSet<string> { @"./repo\.npmrc" });

        await Assert.That(() => fileSystem.ReadAllText("repo/.npmrc")).Throws<IOException>();
    }

    [Test]
    public async Task Reads_CountsContentHandedOut_NotAttempts()
    {
        var fileSystem = new FakeFileSystem(
            new Dictionary<string, string> { ["repo/.npmrc"] = "registry=x", ["repo/denied"] = "x" },
            new HashSet<string> { "repo/denied" });

        fileSystem.ReadAllText("repo/.npmrc");
        await Assert.That(() => fileSystem.ReadAllText("repo/denied")).Throws<IOException>();

        await Assert.That(fileSystem.Reads).IsEqualTo(1).Because("a denied read must not count as content handed out");
    }
}
