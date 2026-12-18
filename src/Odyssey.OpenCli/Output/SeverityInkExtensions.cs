using Odyssey.ConsoleUi.Output;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Output;

internal static class SeverityInkExtensions
{
    extension(Ink)
    {
        /// <summary>The ink for a severity word: Medium has none, so it prints in the terminal's normal color.</summary>
        public static Ink? For(Severity severity) => severity switch
        {
            Severity.Critical => Ink.Critical,
            Severity.High => Ink.Warning,
            Severity.Low => Ink.Dim,
            _ => null,
        };
    }
}
