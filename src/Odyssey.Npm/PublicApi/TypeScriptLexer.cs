namespace Odyssey.Npm.PublicApi;

/// <summary>Splits a type definition file into tokens.</summary>
internal sealed class TypeScriptLexer
{
    /// <summary>Far above any real name. A longer one would be written again on each line about it.</summary>
    internal const int MaxNameLength = 1000;

    /// <summary>Several times what the largest real file has.</summary>
    internal const int MaxTokens = 5_000_000;

    private const char ByteOrderMark = '\uFEFF';

    private const char Template = '`';

    private const char Hole = '{';

    private readonly string _text;
    private readonly List<Token> _tokens = [];
    private readonly List<string> _references = [];
    private int _at;
    private string _doc = string.Empty;
    private bool _isFirstOnLine = true;

    private TypeScriptLexer(string text) => _text = text;

    /// <summary>The tokens, the last one an <see cref="TokenKind.End"/>, and the files its <c>reference path</c> lines name.</summary>
    /// <exception cref="InvalidDataException">The text is not TypeScript.</exception>
    public static (IReadOnlyList<Token> Tokens, IReadOnlyList<string> References) Read(string text)
    {
        var lexer = new TypeScriptLexer(text);
        while (lexer._at < text.Length)
            lexer.ReadNext();

        lexer.Add(TokenKind.End, string.Empty);
        return (lexer._tokens, lexer._references);
    }

    private void ReadNext()
    {
        var c = _text[_at];
        if (char.IsWhiteSpace(c) || c == ByteOrderMark)
        {
            _isFirstOnLine |= c is '\n' or '\r';
            _at++;
        }
        else if (c == '/' && Peek(1) is '/' or '*')
        {
            ReadComment();
        }
        else if (IsNamePart(c))
        {
            ReadName(c);
        }
        else if (c is '"' or '\'')
        {
            ReadString(c);
        }
        else if (c == '`')
        {
            SkipTemplate();
            Add(TokenKind.Text, string.Empty);
        }
        else
        {
            var sign = SignAt(c);
            _at += sign.Length;
            Add(TokenKind.Sign, sign);
        }
    }

    private void ReadName(char first)
    {
        var start = _at;
        while (_at < _text.Length && IsNamePart(_text[_at]))
            _at++;
        Add(char.IsAsciiDigit(first) ? TokenKind.Number : TokenKind.Name, Bounded(start, _at));
    }

    private string SignAt(char c) => c switch
    {
        '=' when Peek(1) == '>' => "=>",
        '.' when Peek(1) == '.' && Peek(2) == '.' => "...",
        _ => string.Intern(c.ToString()),
    };

    private void ReadComment()
    {
        if (_text[_at + 1] == '/')
        {
            var end = _text.AsSpan(_at).IndexOfAny('\n', '\r');
            var line = end < 0 ? _text.AsSpan(_at) : _text.AsSpan(_at, end);
            AddReference(line);
            _at += line.Length;
            return;
        }

        var close = _text.IndexOf("*/", _at + 2, StringComparison.Ordinal);
        if (close < 0)
            throw new InvalidDataException("A comment does not end.");

        var comment = _text.AsSpan(_at, close - _at);
        if (comment.StartsWith("/**"))
            _doc = comment.Contains('@') ? comment[3..].ToString() : string.Empty;
        _isFirstOnLine |= comment.Contains('\n');
        _at = close + 2;
    }

    private void AddReference(ReadOnlySpan<char> line)
    {
        const string mark = "path=";
        if (!line.StartsWith("///") || !line.Contains("<reference", StringComparison.Ordinal) || line.IndexOf(mark) is not (>= 0 and var start))
            return;

        var value = line[(start + mark.Length)..];
        if (value.Length > 1 && value[1..].IndexOf(value[0]) is > 0 and var end)
            _references.Add(value.Slice(1, end).ToString());
    }

    private void ReadString(char quote)
    {
        var start = ++_at;
        while (_at < _text.Length && _text[_at] != quote)
            _at += _text[_at] == '\\' ? 2 : 1;
        if (_at >= _text.Length)
            throw new InvalidDataException("A string does not end.");

        var isName = _at - start <= MaxNameLength;
        var value = isName ? _text[start.._at] : string.Empty;
        _at++;
        Add(TokenKind.Text, value);
    }

    /// <summary>Skips a template literal type, whose <c>${}</c> parts may hold others.</summary>
    private void SkipTemplate()
    {
        var open = new Stack<char>([Template]);
        for (_at++; open.Count > 0 && _at < _text.Length; _at++)
        {
            var c = _text[_at];
            switch (open.Peek(), c)
            {
                case (Template, '\\'):
                    _at++;
                    break;
                case (Template, '$') when Peek(1) == Hole:
                    _at++;
                    open.Push(Hole);
                    break;
                case (Template, Template) or (Hole, '}'):
                    open.Pop();
                    break;
                case (Hole, Template or Hole):
                    open.Push(c);
                    break;
                default:
                    break;
            }
        }

        if (open.Count > 0)
            throw new InvalidDataException("A template literal does not end.");
    }

    private void Add(TokenKind kind, string text)
    {
        if (_tokens.Count == MaxTokens)
            throw new InvalidDataException("A type definition file has too much in it.");

        _tokens.Add(new Token(kind, text, _doc, _isFirstOnLine));
        _doc = string.Empty;
        _isFirstOnLine = false;
    }

    private string Bounded(int start, int end) => end - start > MaxNameLength
        ? throw new InvalidDataException("A name is too long.")
        : _text[start..end];

    private char Peek(int ahead) => _at + ahead < _text.Length ? _text[_at + ahead] : '\0';

    private static bool IsNamePart(char c) => char.IsLetterOrDigit(c) || c is '_' or '$' or '#' || char.IsSurrogate(c);
}
