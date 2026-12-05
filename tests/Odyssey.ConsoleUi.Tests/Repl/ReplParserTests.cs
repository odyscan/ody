using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class ReplParserTests
{
    [Test]
    public async Task CreateConfiguration_DisablesResponseFileExpansion()
    {
        var configuration = ReplParser.CreateConfiguration();

        await Assert.That(configuration.ResponseFileTokenReplacer).IsNull();
    }

    [Test]
    public async Task CreateConfiguration_ReturnsAFreshInstancePerCall()
    {
        await Assert.That(ReplParser.CreateConfiguration())
            .IsNotSameReferenceAs(ReplParser.CreateConfiguration());
    }
}
