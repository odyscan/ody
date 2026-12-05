using System.Text.RegularExpressions;

namespace Odyssey.Abstractions.Security.CredentialTrust;

/// <summary>
/// Resolves environment-variable references in a config value, so secrets stay out of committed config.
/// </summary>
public static partial class EnvironmentVariableReferenceExtensions
{
    extension(string value)
    {
        /// <summary>
        /// Replaces every reference with its value from <paramref name="lookup"/>, the process environment by
        /// default. Returns <see langword="null"/> when any is unset or blank, so a half-filled secret is
        /// never sent.
        /// </summary>
        public string? ResolveEnvironmentReferences(
            Func<string, string?>? lookup = null,
            EnvironmentReferenceSyntax syntax = EnvironmentReferenceSyntax.All)
        {
            ArgumentNullException.ThrowIfNull(value);

            if (value.Length == 0)
            {
                return value;
            }

            var resolve = lookup ?? Environment.GetEnvironmentVariable;

            var missing = false;
            var result = PatternFor(syntax).Replace(value, match =>
            {
                var name = match.Groups["name"].Value;
                var resolved = resolve(name);
                if (string.IsNullOrEmpty(resolved))
                {
                    missing = true;
                    return string.Empty;
                }

                return resolved;
            });

            return missing ? null : result;
        }

        /// <summary>Whether <paramref name="value"/> is exactly one reference and nothing else.</summary>
        internal bool IsSoleEnvironmentReference(EnvironmentReferenceSyntax syntax = EnvironmentReferenceSyntax.All) =>
            PatternFor(syntax).Match(value) is { Success: true } match && match.Length == value.Length;
    }

    private static Regex PatternFor(EnvironmentReferenceSyntax syntax) => syntax switch
    {
        EnvironmentReferenceSyntax.Brace => BracePattern(),
        EnvironmentReferenceSyntax.Percent => PercentPattern(),
        _ => AllPattern(),
    };

    [GeneratedRegex(@"\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex BracePattern();

    [GeneratedRegex(@"%(?<name>[A-Za-z_][A-Za-z0-9_]*)%")]
    private static partial Regex PercentPattern();

    [GeneratedRegex(@"\$\{(?<name>[A-Za-z_][A-Za-z0-9_]*)\}|%(?<name>[A-Za-z_][A-Za-z0-9_]*)%")]
    private static partial Regex AllPattern();
}
