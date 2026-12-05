using Odyssey.ConsoleUi.Rendering;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ConsoleVersionTests
{
    [Test]
    public async Task FromAssembly_StripsBuildMetadataSuffix()
    {
        var version = ConsoleVersion.FromAssembly(typeof(ConsoleVersionTests).Assembly);

        await Assert.That(version).IsNotEmpty();
        await Assert.That(version).DoesNotContain("+").Because("the informational version usually ends in \"+<commit>\"");
    }

    [Test]
    public async Task FromAssembly_NullArgument_Throws()
    {
        await Assert.That(() => ConsoleVersion.FromAssembly(null!)).Throws<ArgumentNullException>();
    }
}
