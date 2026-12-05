using Odyssey.ConsoleUi.Repl;

namespace Odyssey.ConsoleUi.Tests.Repl;

/// <summary>
/// Drives the real PrettyPrompt loop: one Enter runs the line as typed, Tab accepts a completion or
/// opens the window, Ctrl-D submits the exit verb, and the prompt keeps its history across reads.
/// </summary>
public sealed class ReplPromptSubmitTests
{
    [Test]
    public async Task Enter_WithCompletionWindowOpen_SubmitsTextAsTyped()
    {
        var console = new FakePromptConsole().Type("rep").Enter();
        await using var prompt = new ReplPrompt(Sample.NestedRegistry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("rep");
    }

    [Test]
    public async Task Tab_WithCompletionWindowOpen_CommitsSelectedCompletion()
    {
        var console = new FakePromptConsole().Type("rep").Tab().Enter();
        await using var prompt = new ReplPrompt(Sample.NestedRegistry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("report list").Because("\"report list\" sorts first");
    }

    [Test]
    public async Task Tab_AfterClosingTheWindow_ReopensItAndCommits()
    {
        var console = new FakePromptConsole().Type("rep").Escape().Tab().Tab().Enter();
        await using var prompt = new ReplPrompt(Sample.NestedRegistry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("report list").Because("after Escape the first Tab reopens the window and the second accepts");
    }

    [Test]
    public async Task Prompt_ReuseAcrossReads_KeepsHistoryRecall()
    {
        var console = new FakePromptConsole().Type("scan").Enter().UpArrow().Enter();
        await using var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: console);

        var first = await prompt.ReadLineAsync(CancellationToken.None);
        var second = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(first).IsEqualTo("scan");
        await Assert.That(second).IsEqualTo("scan").Because("the Prompt is reused, so the second read starts clean while Up still recalls the first line");
    }

    [Test]
    public async Task ShiftEnter_WithCompletionWindowOpen_InsertsSoftNewline()
    {
        var console = new FakePromptConsole().Type("rep").ShiftEnter().Type("show").Enter();
        await using var prompt = new ReplPrompt(Sample.NestedRegistry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line?.ReplaceLineEndings("\n")).IsEqualTo("rep\nshow").Because("Shift+Enter keeps the soft newline even with the window open, and PrettyPrompt inserts the platform newline (\\r\\n on Windows)");
    }

    [Test]
    public async Task Tab_WithFlagPrefix_CommitsFlagOnMultiWordCommand()
    {
        var console = new FakePromptConsole().Type("details npm --ver").Tab().Enter();
        await using var prompt = new ReplPrompt(Sample.NestedRegistry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("details npm --version").Because("accepting replaces only \"--ver\" (span 12..17), not the first word");
    }

    [Test]
    public async Task Enter_OnEmptyInput_SubmitsEmptyLine()
    {
        var console = new FakePromptConsole().Enter();
        await using var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo(string.Empty).Because("null means end of input, so a bare Enter would quit the REPL");
    }

    [Test]
    public async Task CtrlD_SubmitsExitVerb()
    {
        var console = new FakePromptConsole().CtrlD();
        await using var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("exit").Because("the status bar promises \"exit: Ctrl-D\", so the reader must leave on it");
    }

    [Test]
    public async Task CtrlD_AsTheDigitFourKeyOnWindows_SubmitsExitVerb()
    {
        var console = new FakePromptConsole().CtrlDOnTheDigitFourKey();
        await using var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("exit");
    }

    [Test]
    public async Task CtrlD_WithTypedText_DiscardsItAndSubmitsExitVerb()
    {
        var console = new FakePromptConsole().Type("scan").CtrlD();
        await using var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("exit");
    }

    [Test]
    public async Task Tab_WithNoMatchingCompletions_SubmitsTextAsTyped()
    {
        var console = new FakePromptConsole().Type("zzz").Tab().Enter();
        await using var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: console);

        var line = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(line).IsEqualTo("zzz").Because("\"zzz\" matches nothing, so Tab inserts nothing and Enter still works");
    }

    [Test]
    public async Task DownArrow_AfterRecallingOlderEntry_ReturnsToNewerEntry()
    {
        var console = new FakePromptConsole()
            .Type("scan").Enter()
            .Type("status").Enter()
            .UpArrow().UpArrow().DownArrow().Enter();
        await using var prompt = new ReplPrompt(Sample.Registry(), Sample.Theme, console: console);

        var first = await prompt.ReadLineAsync(CancellationToken.None);
        var second = await prompt.ReadLineAsync(CancellationToken.None);
        var third = await prompt.ReadLineAsync(CancellationToken.None);

        await Assert.That(first).IsEqualTo("scan");
        await Assert.That(second).IsEqualTo("status");
        await Assert.That(third).IsEqualTo("status").Because("history is [scan, status]: Up Up recalls \"scan\", Down steps forward to \"status\"");
    }
}
