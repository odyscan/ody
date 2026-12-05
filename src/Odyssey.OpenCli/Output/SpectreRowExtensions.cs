using Spectre.Console;

namespace Odyssey.OpenCli.Output;

/// <summary>Adds rows and fields with every value escaped, since Spectre reads a string cell as markup.</summary>
internal static class SpectreRowExtensions
{
    public static Table AddEscapedRow(this Table table, params string[] cells) =>
        table.AddRow(cells.Select(Markup.Escape).ToArray());

    extension(Grid grid)
    {
        public Grid AddField(OutputContext context, string label, string value) =>
            grid.AddRow(context.Heading(label), Markup.Escape(value));
    }
}
