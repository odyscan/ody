using System.Text.RegularExpressions;

namespace Odyssey.OpenCli.Output;

internal static partial class ShellArgumentExtensions
{
    /// <summary>
    /// What PowerShell, cmd or Git Bash would expand, or take as the closing quote, inside double quotes. No quoting is
    /// safe in all three.
    /// </summary>
    private const string ExpandedOnWindows = "$`%!\"\u201c\u201d\u201e";

    extension(string argument)
    {
        /// <summary>
        /// The argument to paste into a shell of this system, bare when no shell treats it specially, else quoted; null
        /// when no quoting is safe. On Windows, <c>\</c> becomes <c>/</c>, since Git Bash drops a bare <c>\</c>.
        /// </summary>
        public string? ToShellArgument(bool windows)
        {
            var typed = windows ? argument.Replace('\\', '/') : argument;
            return typed.Any(char.IsControl) ? null
                : PlainWord().IsMatch(typed) ? typed
                : windows ? (typed.AsSpan().ContainsAny(ExpandedOnWindows) ? null : $"\"{typed}\"")
                : typed.AsSpan().ContainsAny("$`\"\\!") ? $"'{typed.Replace("'", @"'\''", StringComparison.Ordinal)}'"
                : $"\"{typed}\"";
        }

        /// <summary>
        /// The argument to type in ody's own shell, which expands nothing and has no escapes; null when it holds both
        /// quotes.
        /// </summary>
        public string? ToOdyShellArgument() =>
            argument.Any(char.IsControl) ? null
            : !argument.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'') ? argument
            : !argument.Contains('"', StringComparison.Ordinal) ? $"\"{argument}\""
            : !argument.Contains('\'', StringComparison.Ordinal) ? $"'{argument}'"
            : null;
    }

    [GeneratedRegex(@"^[\p{L}\p{N}._/:+-]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainWord();
}
