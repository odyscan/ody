using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Tests.Repl;
using PrettyPrompt.Highlighting;

namespace Odyssey.ConsoleUi.Tests;

public sealed class ReplSyntaxTests
{
    private static readonly AnsiColor Command = ReplSyntax.ToColor(Sample.Theme.CommandColor);
    private static readonly AnsiColor Flag = ReplSyntax.ToColor(Sample.Theme.ParameterColor);

    private static IReadOnlyList<FormatSpan> Highlight(string text) =>
        ReplSyntax.Highlight(text, CommandRegistryFactory.Create(SyntheticCli.BuildRoot(), includeWorkspaceCommands: true), Sample.Theme);

    /// <summary>Each word's colour by name, in order, e.g. <c>"command flag value"</c>.</summary>
    private static string Colors(string text) => string.Join(' ', Highlight(text).Select(span => span.Formatting.Foreground switch
    {
        var c when c == Command => "command",
        var c when c == Flag => "flag",
        var c when c == AnsiColor.White => "value",
        var c when c == AnsiColor.Red => "red",
        var c => $"{c}",
    }));

    [Test]
    public async Task Highlight_KnownCommand_UsesCommandColor()
    {
        var spans = Highlight("greet");

        await Assert.That(spans.Count).IsEqualTo(1);
        await Assert.That(spans[0].Start).IsEqualTo(0);
        await Assert.That(spans[0].Length).IsEqualTo(5);
        await Assert.That(Colors("greet")).IsEqualTo("command");
    }

    [Test]
    public async Task Highlight_UnknownCommand_UsesRed()
    {
        await Assert.That(Colors("bogus")).IsEqualTo("red");
    }

    [Test]
    public async Task Highlight_CommandWithFlag_ColorsEachWord()
    {
        var spans = Highlight("echo --path .");

        await Assert.That(spans[1].Start).IsEqualTo(5);
        await Assert.That(spans[1].Length).IsEqualTo(6);
        await Assert.That(Colors("echo --path .")).IsEqualTo("command flag value");
    }

    [Test]
    public async Task Highlight_MultiWordCommand_ColorsBothWordsAsCommand()
    {
        await Assert.That(Colors("report show --format")).IsEqualTo("command command flag");
    }

    [Test]
    public async Task Highlight_GroupWordAlone_UsesCommandColor()
    {
        await Assert.That(Colors("report")).IsEqualTo("command");
    }

    [Test]
    public async Task Highlight_UnknownWordAfterGroup_UsesRed()
    {
        await Assert.That(Colors("report bogus")).IsEqualTo("command red");
    }

    [Test]
    [Arguments("echo -p")]
    [Arguments("echo --verbose")]
    [Arguments("report show --help")]
    [Arguments("greet -h")]
    public async Task Highlight_AliasOrInheritedGlobalFlag_IsKnown(string text)
    {
        await Assert.That(Colors(text)).EndsWith(" flag");
    }

    [Test]
    [Arguments("echo --bogus")]
    [Arguments("greet --bogus")]
    [Arguments("history --bogus")]
    public async Task Highlight_UnknownFlagAfterKnownCommand_UsesRed(string text)
    {
        await Assert.That(Colors(text)).EndsWith(" red");
    }

    [Test]
    [Arguments("echo --path=.")]
    [Arguments("echo -p:.")]
    public async Task Highlight_FlagWithAttachedValue_IsKnown(string text)
    {
        await Assert.That(Colors(text)).IsEqualTo("command flag");
    }

    [Test]
    public async Task Highlight_UnknownFlagWithAttachedValue_UsesRed()
    {
        await Assert.That(Colors("echo --bogus=.")).IsEqualTo("command red");
    }

    [Test]
    [Arguments("echo --times -1")]
    [Arguments("echo --times -0.5")]
    public async Task Highlight_NegativeNumber_IsAValue(string text)
    {
        await Assert.That(Colors(text)).IsEqualTo("command flag value");
    }

    [Test]
    public async Task Highlight_FlagAfterUnknownCommand_IsNotJudged()
    {
        await Assert.That(Colors("bogus --x")).IsEqualTo("red flag");
    }

    [Test]
    public async Task Highlight_Empty_ReturnsNothing()
    {
        await Assert.That(Highlight(string.Empty)).IsEmpty();
    }

    [Test]
    public async Task ToColor_HexString_ParsesRgb()
    {
        await Assert.That(ReplSyntax.ToColor("#00d4ff")).IsEqualTo(AnsiColor.Rgb(0x00, 0xd4, 0xff));
    }

    [Test]
    public async Task ToColor_StandardColorName_UsesTheTerminalsColor()
    {
        await Assert.That(ReplSyntax.ToColor("teal")).IsEqualTo(AnsiColor.Cyan);
        await Assert.That(ReplSyntax.ToColor("maroon")).IsEqualTo(AnsiColor.Red);
        await Assert.That(ReplSyntax.ToColor("aqua")).IsEqualTo(AnsiColor.BrightCyan);
    }
}
