using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Odyssey.OpenCli.Tests.Architecture;

/// <summary>
/// No new <c>//</c> or <c>/* */</c> comments and no XML doc block over <see cref="MaxDocLines"/> lines in C# under
/// this repo. Files that still have some are listed in <c>Baselines/</c>, and their counts may only go down.
/// </summary>
public sealed partial class CommentRatchetTests
{
    /// <summary>
    /// The markers this repo uses, each read by a tool or an architecture test. Only a one-line <c>//</c> comment can
    /// be one.
    /// </summary>
    internal static readonly string[] Markers = ["copy:", "ecosystem-literal:", "ponytail:", "size:", "types:"];

    internal const int MaxDocLines = 6;

    private static readonly string[] SkippedFolders = ["bin", "obj", "artifacts", "TestResults", "node_modules"];

    [Test]
    public async Task CommentLines_MatchTheBaseline()
    {
        var mismatches = string.Join('\n', Mismatches(ReadBaseline("comments.txt"), CountPerFile(OpenCliRoot(), CountCommentLinesIn)));

        await Assert.That(mismatches).IsEmpty()
            .Because("each line is 'path<TAB>actual (baseline N)'. A rise means a new comment: delete it and "
                + "say the why in a name, a test or an ADR. A drop means a comment went: copy the new count "
                + "into Baselines/comments.txt, or delete the line at 0");
    }

    [Test]
    public async Task DocLinesOverTheLimit_MatchTheBaseline()
    {
        var mismatches = string.Join('\n', Mismatches(ReadBaseline("xml-docs.txt"), CountPerFile(OpenCliRoot(), CountDocLinesOverLimitIn)));

        await Assert.That(mismatches).IsEmpty()
            .Because($"each line is 'path<TAB>actual (baseline N)', N being the lines past {MaxDocLines} in the file's "
                + $"XML doc blocks. A rise means a block grew past {MaxDocLines} lines: cut it, or start a block that must stay long "
                + "with '/// <remarks>security: <reason>'. A drop means a block got shorter: copy the new count "
                + "into Baselines/xml-docs.txt, or delete the line at 0");
    }

    [Test]
    [Arguments("/// <summary>One.</summary>", 0)]
    [Arguments("/// a\n/// b\n/// c\n/// d\n/// e\n/// f\nclass C;", 0)]
    [Arguments("/// a\n/// b\n/// c\n/// d\n/// e\n/// f\n/// g\nclass C;", 1)]
    [Arguments("/// a\r\n/// b\r\n/// c\r\n/// d\r\n/// e\r\n/// f\r\n/// g\r\n/// h\r\nclass C;", 2)]
    [Arguments("/// a\n/// b\n/// c\n/// d\nclass C;\n/// a\n/// b\n/// c\n/// d\nclass D;", 0)]
    [Arguments("/// a\n/// b\n/// c\n/// d\n/// e\n/// f\n/// <remarks>security: keeps a token out of logs</remarks>\nclass C;", 0)]
    [Arguments("/// a\n/// b\n/// c\n/// d\n/// e\n/// f\n/// <remarks>security:</remarks>\nclass C;", 1)]
    [Arguments("/// a\n/// b\n/// c\n/// d\n/// e\n/// <remarks>security:\n/// the reason must be on this line</remarks>\nclass C;", 1)]
    [Arguments("/// a\n/// b\n/// c\n/// d\n/// e\n/// f\n/// <remarks>security: <see cref=\"C\"/> logs a token</remarks>\nclass C;", 0)]
    [Arguments("/// a\n/// b\n/// c\n/// d\n/// e\n/// f\n/// <remarks>Not <remarks>security: here</remarks>\nclass C;", 1)]
    [Arguments("// a\n// b\n// c\n// d\n// e\n// f\n// g\nclass C;", 0)]
    public async Task CountDocLinesOverLimitIn_CountsLinesPastTheLimitPerBlock(string source, int expected)
    {
        await Assert.That(CountDocLinesOverLimitIn(source)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("// one", 1)]
    [Arguments("/* one\r\n   two */", 2)]
    [Arguments("/* one\n   two\n   three */", 3)]
    [Arguments("/// <summary>Docs.</summary>", 0)]
    [Arguments("/** <summary>Docs.</summary>\n */", 2)]
    [Arguments("#pragma warning disable CA1822 // reason", 0)]
    [Arguments("string Url = \"https://example.com\";", 0)]
    [Arguments("var x = 1; // trailing", 1)]
    [Arguments("// copy: no shared library references it", 0)]
    [Arguments("// ecosystem-literal: a source type's word", 0)]
    [Arguments("// ponytail: global lock", 0)]
    [Arguments("// size: wire DTOs", 0)]
    [Arguments("// types: wire DTOs", 0)]
    [Arguments("/* size: not a marker in a block */", 1)]
    [Arguments("//size: needs the space", 1)]
    [Arguments("// sized to fit", 1)]
    public async Task CountCommentLinesIn_CountsOnlyCommentsThatAreNotMarkers(string source, int expected)
    {
        await Assert.That(CountCommentLinesIn(source)).IsEqualTo(expected);
    }

    [Test]
    public async Task Mismatches_FlagsEveryDifferenceFromTheBaseline()
    {
        var baseline = new Dictionary<string, int>(StringComparer.Ordinal) { ["same"] = 2, ["rose"] = 1, ["fell"] = 3, ["gone"] = 1 };
        var actual = new Dictionary<string, int>(StringComparer.Ordinal) { ["same"] = 2, ["rose"] = 2, ["fell"] = 1, ["new"] = 1 };

        await Assert.That(Mismatches(baseline, actual)).IsEquivalentTo(
            ["fell\t1 (baseline 3)", "gone\t0 (baseline 1)", "new\t1 (baseline 0)", "rose\t2 (baseline 1)"]);
    }

    [Test]
    public async Task CountPerFile_SkipsBuildOutput()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "src", "obj"));
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "src", "A.cs"), "// one");
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "src", "obj", "B.cs"), "// one");

            await Assert.That(CountPerFile(root, CountCommentLinesIn)).IsEquivalentTo(new Dictionary<string, int> { ["src/A.cs"] = 1 });
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    internal static int CountCommentLinesIn(string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantTrivia()
            .Sum(trivia => trivia.Kind() switch
            {
                SyntaxKind.SingleLineCommentTrivia => IsMarker(trivia.ToString()) ? 0 : 1,
                SyntaxKind.MultiLineCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia => trivia.ToString().Split('\n').Length,
                _ => 0,
            });

    internal static int CountDocLinesOverLimitIn(string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantTrivia()
            .Where(trivia => trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia))
            .Select(trivia => trivia.ToFullString())
            .Where(doc => !SecurityRemarks().IsMatch(doc))
            .Sum(doc => Math.Max(0, doc.TrimEnd('\r', '\n').Split('\n').Length - MaxDocLines));

    [GeneratedRegex(@"^[ \t]*/// <remarks>security:[ \t]*(?!</remarks>)\S", RegexOptions.Multiline)]
    private static partial Regex SecurityRemarks();

    private static bool IsMarker(string comment) =>
        Markers.Any(marker => comment.StartsWith("// " + marker, StringComparison.Ordinal));

    internal static Dictionary<string, int> CountPerFile(DirectoryInfo root, Func<string, int> count) =>
        root.EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(file => (File: file, Path: Path.GetRelativePath(root.FullName, file.FullName).Replace('\\', '/')))
            .Where(file => !file.Path.Split('/').Any(segment => SkippedFolders.Contains(segment, StringComparer.Ordinal)))
            .Select(file => (file.Path, Count: count(File.ReadAllText(file.File.FullName))))
            .Where(file => file.Count > 0)
            .ToDictionary(file => file.Path, file => file.Count, StringComparer.Ordinal);

    internal static IEnumerable<string> Mismatches(Dictionary<string, int> baseline, Dictionary<string, int> actual) =>
        baseline.Keys.Union(actual.Keys, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(path => (Path: path, Baseline: baseline.GetValueOrDefault(path), Actual: actual.GetValueOrDefault(path)))
            .Where(file => file.Baseline != file.Actual)
            .Select(file => $"{file.Path}\t{file.Actual} (baseline {file.Baseline})");

    private static Dictionary<string, int> ReadBaseline(string name, [CallerFilePath] string callerFilePath = "") =>
        File.ReadAllLines(Path.Combine(Path.GetDirectoryName(callerFilePath)!, "Baselines", name))
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('\t'))
            .ToDictionary(fields => fields[0], fields => int.Parse(fields[1], CultureInfo.InvariantCulture), StringComparer.Ordinal);

    private static DirectoryInfo OpenCliRoot([CallerFilePath] string callerFilePath = "")
    {
        var directory = new FileInfo(callerFilePath).Directory;
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Odyssey.OpenCli.slnx")))
        {
            directory = directory.Parent;
        }

        return directory ?? throw new InvalidOperationException("No Odyssey.OpenCli.slnx above " + callerFilePath);
    }
}
