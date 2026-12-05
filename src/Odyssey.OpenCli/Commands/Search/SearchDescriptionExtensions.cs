using Odyssey.ConsoleUi.Theming;

namespace Odyssey.OpenCli.Commands.Search;

internal static class SearchDescriptionExtensions
{
    private const int MaxWidth = 80;

    extension(string? description)
    {
        /// <summary>The description cut to the table's width, or a dash when there is none.</summary>
        public string ToDescriptionCell() =>
            string.IsNullOrEmpty(description) ? "-" : ConsoleText.Truncate(description, MaxWidth);
    }
}
