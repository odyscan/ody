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
    public async Task Mark_ColorOff_CarriesNoStyle()
    {
        var marked = OutputContext.Text(TextWriter.Null).Mark(Ink.Dim, "a[b]");

        await Assert.That(marked).IsEqualTo("a[[b]]")
            .Because("Spectre's plain console resets the terminal's colors for any style, even dim");
    }

    [Test]
    public async Task Mark_ColorOn_IsInTheInk()
    {
        var marked = (OutputContext.Text(TextWriter.Null) with { Color = true }).Mark(Ink.Dim, "a[b]");

        await Assert.That(marked).IsEqualTo("[dim]a[[b]][/]");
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
