using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests.Repl;

public sealed class ReplActivationTests
{
    [Test]
    public async Task ShouldOfferRepl_WhenNeitherStreamRedirected_ReturnsTrue()
    {
        await Assert.That(ReplActivation.ShouldOfferRepl(inputRedirected: false, outputRedirected: false))
            .IsTrue();
    }

    [Test]
    public async Task ShouldOfferRepl_WhenStdinRedirected_ReturnsFalse()
    {
        await Assert.That(ReplActivation.ShouldOfferRepl(inputRedirected: true, outputRedirected: false))
            .IsFalse();
    }

    [Test]
    public async Task ShouldOfferRepl_WhenStdoutRedirected_ReturnsFalse()
    {
        await Assert.That(ReplActivation.ShouldOfferRepl(inputRedirected: false, outputRedirected: true))
            .IsFalse().Because("\"ody > status.txt\" wants status output in the file, not a prompt");
    }

    [Test]
    public async Task ShouldOfferRepl_WhenBothStreamsRedirected_ReturnsFalse()
    {
        await Assert.That(ReplActivation.ShouldOfferRepl(inputRedirected: true, outputRedirected: true))
            .IsFalse();
    }
}
