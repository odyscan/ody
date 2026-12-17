using Spectre.Console;

namespace Odyssey.OpenCli.Output;

/// <summary>Adds rows and fields as plain text, since Spectre reads a string cell as markup and emoji shortcodes.</summary>
internal static class SpectreRowExtensions
{
    extension(Table table)
    {
        public Table AddTextRow(params string[] cells) => table.AddRow(cells.Select(cell => new Text(cell)));
    }

    extension(Grid grid)
    {
        public Grid AddField(OutputContext context, string label, string value) =>
            grid.AddRow(new Markup(context.Heading(label)), new Text(value));
    }
}
