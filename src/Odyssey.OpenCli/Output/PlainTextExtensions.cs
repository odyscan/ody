namespace Odyssey.OpenCli.Output;

internal static class PlainTextExtensions
{
    extension(string text)
    {
        /// <summary>Strips control characters, so a name from the scanned repository cannot fake a line.</summary>
        public string WithoutControlCharacters() =>
            text.Any(char.IsControl) ? new string([.. text.Where(c => !char.IsControl(c))]) : text;
    }
}
