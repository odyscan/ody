using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Odyssey.OpenCli.Tests.Architecture;

/// <summary>
/// Every failing exit code in <c>ody</c> comes from the shared failure call, so <c>--json</c> always gets its error
/// object. The few methods that may return one directly are listed in <see cref="Allowed"/>, each with its reason.
/// </summary>
public sealed class FailureCallArchitectureTests
{
    private static readonly string[] FailureCalls = ["Fail", "FailUnexpected", "WriteFailure", "WriteErrorObject"];

    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["CliBootstrapper.cs: InvokeAsync"] = "a cancelled run exits 1 silently, as System.CommandLine's handler did",
        ["Commands/Details/DetailsNpmCommandHandler.cs: RunAsync"] = "the JSON result, with a null package, is printed",
        ["Commands/Details/DetailsNuGetCommandHandler.cs: RunAsync"] = "the JSON result, with a null package, is printed",
        ["Commands/Scan/ScanCommandHandler.cs: ScanAsync"] = "the scan result is printed before a failure exits 1",
        ["Commands/Trust/TrustCommandHandler.cs: Remove"] = "the 'not trusted' result is printed before exiting 5",
    };

    [Test]
    public async Task FailingExitCodes_GoThroughTheFailureCall()
    {
        var root = OpenCliSource();
        var bypasses = root.EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Where(file => !file.FullName.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(file => MethodsBypassingTheCall(File.ReadAllText(file.FullName))
                .Select(method => $"{Path.GetRelativePath(root.FullName, file.FullName).Replace('\\', '/')}: {method}"))
            .Distinct()
            .Where(entry => !Allowed.ContainsKey(entry))
            .Order(StringComparer.Ordinal);

        await Assert.That(string.Join('\n', bypasses)).IsEmpty()
            .Because("return 'context.Fail(...)' or 'steps.Fail(...)' so the stderr sentence and the --json error "
                + "object come from one place; a method that already printed its result goes in Allowed, with why");
    }

    [Test]
    [Arguments("int F() => ExitCodes.IoError;", "F")]
    [Arguments("int F() { return 3; }", "F")]
    [Arguments("int F() => 4;", "F")]
    [Arguments("int F() => context.Fail(\"scan\", ExitCodes.IoError, \"m\");", "")]
    [Arguments("int F() => steps.Fail(x ? ExitCodes.InvalidUsage : ExitCodes.IoError, \"m\");", "")]
    [Arguments("int F() => ExitCodes.Success;", "")]
    [Arguments("int F() { return 0; }", "")]
    [Arguments("string F() => ExitCodes.ErrorCode(2);", "")]
    public async Task MethodsBypassingTheCall_FindsOnlyBypasses(string source, string expected)
    {
        var found = string.Join(',', MethodsBypassingTheCall($"class C {{ {source} }}").Distinct());

        await Assert.That(found).IsEqualTo(expected);
    }

    private static IEnumerable<string> MethodsBypassingTheCall(string source)
    {
        var nodes = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().ToList();
        var failingCodes = nodes.OfType<MemberAccessExpressionSyntax>()
            .Where(access => access.Expression is IdentifierNameSyntax { Identifier.Text: "ExitCodes" }
                && access.Name.Identifier.Text != nameof(ExitCodes.Success)
                && access.Parent is not InvocationExpressionSyntax
                && !access.Ancestors().OfType<InvocationExpressionSyntax>().Any(IsFailureCall));
        var nonZeroLiterals = nodes.OfType<LiteralExpressionSyntax>()
            .Where(literal => literal.IsKind(SyntaxKind.NumericLiteralExpression)
                && literal.Token.Value is int and not 0
                && literal.Parent is ReturnStatementSyntax or ArrowExpressionClauseSyntax);

        return failingCodes.Cast<SyntaxNode>().Concat(nonZeroLiterals).Select(EnclosingMethod);
    }

    private static string EnclosingMethod(SyntaxNode node) =>
        node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? "(outside a method)";

    private static bool IsFailureCall(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => FailureCalls.Contains(member.Name.Identifier.Text),
            IdentifierNameSyntax name => FailureCalls.Contains(name.Identifier.Text),
            _ => false,
        };

    private static DirectoryInfo OpenCliSource([CallerFilePath] string callerFilePath = "")
    {
        var directory = new FileInfo(callerFilePath).Directory;
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Odyssey.OpenCli.slnx")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new InvalidOperationException("No Odyssey.OpenCli.slnx above " + callerFilePath)
            : new DirectoryInfo(Path.Combine(directory.FullName, "src", "Odyssey.OpenCli"));
    }
}
