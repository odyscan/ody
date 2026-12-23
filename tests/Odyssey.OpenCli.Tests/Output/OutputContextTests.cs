using Odyssey.ConsoleUi.Output;
using Odyssey.OpenCli.Output;
using Spectre.Console;

namespace Odyssey.OpenCli.Tests.Output;

public sealed class OutputContextTests
{
    [Test]
    public async Task Heading_ColorOff_IsTheEscapedText()
    {
        var heading = OutputContext.Text(TextWriter.Null).Heading("a[b]");

        await Assert.That(heading).IsEqualTo("a[[b]]");
    }

    [Test]
    public async Task Heading_ColorOn_IsBold()
    {
        var heading = (OutputContext.Text(TextWriter.Null) with { Color = true }).Heading("Name");

        await Assert.That(heading).IsEqualTo("[bold]Name[/]");
    }

    [Test]
    public async Task RenderMarkdown_ColorOn_StylesItForAPersonAndColorOffKeepsItForATool()
    {
        var plain = OutputContext.Text(TextWriter.Null);

        await Assert.That((plain with { Color = true }).RenderMarkdown("# Handoff")).IsEqualTo(Ink.Strong.Ansi("Handoff"));
        await Assert.That(plain.RenderMarkdown("# Handoff")).IsEqualTo("# Handoff")
            .Because("piped output and --no-color are read by tools, which need the Markdown itself");
    }

    [Test]
    [Arguments(false, false, "ody scan")]
    [Arguments(true, false, "scan")]
    [Arguments(true, true, "ody scan")]
    public async Task Invocation_OnlyTextInTheShell_DropsOdy(bool shell, bool json, string expected)
    {
        var context = (json ? OutputContext.Json(TextWriter.Null) : OutputContext.Text(TextWriter.Null)) with { Interactive = shell };

        await Assert.That(context.Invocation("scan")).IsEqualTo(expected)
            .Because("a tool that reads --json runs the command outside the shell");
    }

    [Test]
    [Arguments("", "ody scan")]
    [Arguments("../other", "ody scan --path ../other")]
    [Arguments("/home/me/my repo", "ody scan --path \"/home/me/my repo\"")]
    public async Task WorkspaceCommand_QuotesThePathWhenItNeedsIt(string path, string expected)
    {
        var context = OutputContext.Text(TextWriter.Null) with { WorkspacePath = path };

        await Assert.That(context.WorkspaceCommand("scan")).IsEqualTo(expected);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriteCommandLine_ControlCharacters_AreRemoved(bool color)
    {
        var stdout = new StringWriter();

        (OutputContext.Text(stdout) with { Color = color }).WriteCommandLine("Show one: a\u001b[2Kb", Ink.Dim);

        await Assert.That(stdout.ToString()).Contains("Show one: a[2Kb");
    }

    [Test]
    public async Task StyleFor_ColorOff_IsPlain()
    {
        var style = OutputContext.Text(TextWriter.Null).StyleFor(Ink.Dim);

        await Assert.That(style).IsEqualTo(Style.Plain)
            .Because("Spectre's plain console resets the terminal's colors for any style, even dim");
    }

    [Test]
    public async Task StyleFor_ColorOn_IsTheInks()
    {
        var style = (OutputContext.Text(TextWriter.Null) with { Color = true }).StyleFor(Ink.Dim);

        await Assert.That(style).IsEqualTo(Ink.Dim.Style);
    }

    [Test]
    public async Task NewTable_ColorOff_HasTheDefaultBorder()
    {
        var table = OutputContext.Text(TextWriter.Null).NewTable("Name");

        await Assert.That(table.Border).IsEqualTo(TableBorder.Square);
        await Assert.That(table.BorderStyle).IsNull();
    }

    [Test]
    public async Task NewTable_ColorOn_IsRoundedAndColoured()
    {
        var table = (OutputContext.Text(TextWriter.Null) with { Color = true }).NewTable("Name");

        await Assert.That(table.Border).IsEqualTo(TableBorder.Rounded);
        await Assert.That(table.BorderStyle).IsNotNull();
    }

    [Test]
    public async Task CreateConsole_ColorOff_WritesNoAnsi()
    {
        var stdout = new StringWriter();

        Render(OutputContext.Text(stdout));

        await Assert.That(stdout.ToString()).Contains("Name");
        await Assert.That(stdout.ToString()).DoesNotContain("\u001b");
    }

    [Test]
    public async Task CreateConsole_ColorOn_WritesAnsi()
    {
        var stdout = new StringWriter();

        Render(OutputContext.Text(stdout) with { Color = true });

        await Assert.That(stdout.ToString()).Contains("\u001b");
    }

    [Test]
    public async Task Json_Pretty_CarriesTheFlag()
    {
        var context = OutputContext.Json(TextWriter.Null, pretty: true);

        await Assert.That(context.Format).IsEqualTo(OutputFormat.Json);
        await Assert.That(context.Pretty).IsTrue();
        await Assert.That(context.Interactive).IsFalse();
    }

    private static void Render(OutputContext context)
    {
        var table = context.NewTable("Name");
        table.AddRow("lodash");
        context.CreateConsole().Write(table);
    }
}
