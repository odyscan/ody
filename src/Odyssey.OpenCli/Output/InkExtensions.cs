namespace Odyssey.OpenCli.Output;

internal static class InkExtensions
{
    extension(TextWriter error)
    {
        /// <summary>
        /// <paramref name="text"/> in <paramref name="ink"/> when stderr is a terminal that takes color, else as is,
        /// so a piped line keeps its exact bytes.
        /// </summary>
        public string Inked(string text, Ink ink) =>
            error is StatusLineWriter { Colored: true } ? ink.Ansi(text) : text;
    }
}
