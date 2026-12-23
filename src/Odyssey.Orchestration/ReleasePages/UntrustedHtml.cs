using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace Odyssey.Orchestration.ReleasePages;

/// <summary>Parses a page from an unknown host without letting a small one fill the memory.</summary>
/// <remarks>
/// security: HTML has a parser copy each unclosed formatting element, such as <c>b</c>, with its attributes into every
/// later paragraph, so 20 KB can become a million elements. They get a name that HTML gives no such rule.
/// </remarks>
internal static partial class UntrustedHtml
{
    /// <summary>Cypress's changelog, a page of 1.8 MB, has 26,000.</summary>
    private const int MaxElements = 100_000;

    private const string RenamedPrefix = "x-";

    /// <exception cref="InvalidDataException">The page has more than <see cref="MaxElements"/> elements.</exception>
    public static IHtmlDocument Parse(string html)
    {
        var elements = 0;
        var parser = new HtmlParser(new HtmlParserOptions
        {
            OnCreated = (_, _) =>
            {
                if (++elements > MaxElements)
                    throw new InvalidDataException($"The page has more than {MaxElements} elements.");
            },
        });
        return parser.ParseDocument(FormattingTagRegex().Replace(html, $"<$1{RenamedPrefix}$2"));
    }

    /// <summary>The name the page gave the element.</summary>
    public static string NameOf(IElement element) =>
        element.LocalName.StartsWith(RenamedPrefix, StringComparison.Ordinal)
            ? element.LocalName[RenamedPrefix.Length..]
            : element.LocalName;

    [GeneratedRegex(
        @"<(/?)(a|b|big|code|em|font|i|nobr|s|small|strike|strong|tt|u)(?=[\s/>])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 5000)]
    private static partial Regex FormattingTagRegex();
}
