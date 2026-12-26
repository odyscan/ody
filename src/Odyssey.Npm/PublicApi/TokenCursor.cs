using System.Collections.Frozen;

namespace Odyssey.Npm.PublicApi;

/// <summary>A place in a file's tokens, with the skips a reader needs for what it does not follow.</summary>
internal sealed class TokenCursor(IReadOnlyList<Token> tokens)
{
    /// <summary>What a statement can't end on, so a line break after it means nothing.</summary>
    private static readonly FrozenSet<string> Unfinished = new[]
    {
        ":", "|", "&", "=>", "=", ",", ".", "?", "extends", "implements", "keyof", "typeof", "infer", "is", "unique", "asserts", "new", "in",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>What no statement or member starts with, so a line break before it means nothing.</summary>
    private static readonly FrozenSet<string> Continuing = new[]
    {
        ":", "|", "&", "=>", "=", ",", ".", "?", "extends", "implements", "is", ")", "]", ">",
    }.ToFrozenSet(StringComparer.Ordinal);

    public int Position { get; set; }

    public Token Current => tokens[Position];

    public Token Next => tokens[Math.Min(Position + 1, tokens.Count - 1)];

    public bool IsAtEnd => Current.Kind == TokenKind.End;

    /// <summary>Whether a line break ends the statement or member before the current token.</summary>
    public bool IsAtLineEnd =>
        Current.IsFirstOnLine && Position > 0 && !IsIn(Unfinished, tokens[Position - 1])
        && (!IsIn(Continuing, Current) || (Current.Kind == TokenKind.Name && (Next.Is(":") || Next.Is("?"))));

    /// <summary>Whether nothing more of a type can follow.</summary>
    public bool IsAtTypeEnd => IsAtEnd || IsAtLineEnd || (Current.Kind == TokenKind.Sign && Current.Text is ";" or "," or "}" or ")" or ">" or "{" or "=");

    public Token Take()
    {
        var token = Current;
        if (!IsAtEnd)
            Position++;
        return token;
    }

    public bool Take(string text)
    {
        if (!Current.Is(text))
            return false;

        Position++;
        return true;
    }

    /// <summary>Skips one token, or a bracket with everything in it.</summary>
    public void TakeWhole()
    {
        if (Depth(Current) > 0)
            SkipBrackets();
        else
            Take();
    }

    /// <summary>Skips a bracket and everything up to the one that closes it.</summary>
    public void SkipBrackets()
    {
        Position++;
        SkipToClosing();
    }

    /// <summary>Skips the rest of an open bracket, the closing one included.</summary>
    public void SkipToClosing()
    {
        for (var depth = 1; depth > 0 && !IsAtEnd; Position++)
            depth += Depth(Current);
    }

    /// <summary>Skips to the end of the statement or member. True when a comma ended it.</summary>
    public bool SkipToEnd()
    {
        while (!IsAtEnd && !Current.Is("}") && !IsAtLineEnd)
        {
            if (Current.Is(","))
                return Take(",");
            if (Take(";"))
                return false;

            TakeWhole();
        }

        return false;
    }

    private static bool IsIn(FrozenSet<string> words, Token token) =>
        token.Kind is TokenKind.Name or TokenKind.Sign && words.Contains(token.Text);

    private static int Depth(Token token) => token.Kind != TokenKind.Sign ? 0 : token.Text switch
    {
        "(" or "[" or "{" or "<" => 1,
        ")" or "]" or "}" or ">" => -1,
        _ => 0,
    };
}
