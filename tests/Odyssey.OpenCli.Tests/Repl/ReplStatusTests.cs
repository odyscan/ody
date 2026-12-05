using Odyssey.OpenCli.Repl;

namespace Odyssey.OpenCli.Tests.Repl;

public sealed class ReplStatusTests
{
    [Test]
    public async Task DisplayWorkspace_WhenPathIsHomeRoot_CollapsesToTilde()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var status = new ReplStatus("1.2.3", home);

        await Assert.That(status.DisplayWorkspace).IsEqualTo("~");
    }

    [Test]
    public async Task DisplayWorkspace_WhenPathIsUnderHome_CollapsesPrefixToTilde()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var nested = Path.Combine(home, "code", "odyssey");
        var status = new ReplStatus("1.2.3", nested);

        var expected = "~" + Path.DirectorySeparatorChar + Path.Combine("code", "odyssey");
        await Assert.That(status.DisplayWorkspace).IsEqualTo(expected);
    }

    [Test]
    public async Task DisplayWorkspace_WhenPathIsOutsideHome_IsUnchanged()
    {
        var outside = Path.Combine(Path.GetTempPath(), "odyssey-elsewhere");
        var status = new ReplStatus("1.2.3", outside);

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (outside.StartsWith(home, StringComparison.OrdinalIgnoreCase))
        {
            Skip.Test("The temp path is under the home directory on this machine.");
        }

        await Assert.That(status.DisplayWorkspace).IsEqualTo(outside);
    }
}
