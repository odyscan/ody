namespace Odyssey.Npm.PublicApi;

/// <summary>One word, string or sign of a type definition file.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Text">The text, for a string without its quotes.</param>
/// <param name="Doc">The <c>/** */</c> comment before it; empty when there is none.</param>
/// <param name="IsFirstOnLine">Whether a line break comes before it, which may end a statement without a semicolon.</param>
internal readonly record struct Token(TokenKind Kind, string Text, string Doc, bool IsFirstOnLine)
{
    public bool Is(string text) => Kind is TokenKind.Name or TokenKind.Sign && string.Equals(Text, text, StringComparison.Ordinal);
}
