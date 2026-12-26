namespace Odyssey.Npm.PublicApi;

internal enum TokenKind
{
    /// <summary>A name or a keyword. TypeScript allows most keywords as names too.</summary>
    Name,
    Text,
    Number,
    Sign,

    /// <summary>The end of the file.</summary>
    End,
}
