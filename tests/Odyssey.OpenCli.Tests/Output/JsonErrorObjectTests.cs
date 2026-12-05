using System.Text.Json;

namespace Odyssey.OpenCli.Tests.Output;

public sealed class JsonErrorObjectTests : IDisposable
{
    private readonly TempWorkspace _temp = TempWorkspace.Create("odyssey-json-error");

    public void Dispose() => _temp.Dispose();

    [Test]
    public async Task ReportShow_NoMatchUnderJson_PrintsNotFoundObjectAndTheSentence()
    {
        var (exit, stdout, stderr) = await OdyCli.InvokeAsync(
            "report", "show", "--identifier", "NoSuch.Package", "--ecosystem", "nuget", "--path", _temp.Root, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.NotFound);
        await AssertErrorObjectAsync(stdout, "report show", "not-found", "no change report matches the given scope.");
        await Assert.That(stderr).Contains("ody report show: no change report matches the given scope.");
    }

    [Test]
    public async Task Discover_MissingPathUnderJson_PrintsInvalidUsageObject()
    {
        var missing = Path.Combine(_temp.Root, "no-such");

        var (exit, stdout, stderr) = await OdyCli.InvokeAsync("discover", "--path", missing, "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.InvalidUsage);
        await AssertErrorObjectAsync(
            stdout, "discover", "invalid-usage", $"path '{missing}' does not exist or is not a directory.");
        await Assert.That(stderr).Contains($"ody discover: path '{missing}' does not exist or is not a directory.");
    }

    [Test]
    public async Task Track_UnknownOptionUnderJson_PrintsInvalidUsageObjectAndNoHelp()
    {
        var (exit, stdout, stderr) = await OdyCli.InvokeAsync("track", "--unknown-option", "--json");

        await Assert.That(exit).IsEqualTo(1)
            .Because("a parse error keeps System.CommandLine's exit 1, though its code is invalid-usage");
        await AssertErrorObjectAsync(
            stdout, "track", "invalid-usage", "Unrecognized command or argument '--unknown-option'.");
        await Assert.That(stderr).Contains("Unrecognized command or argument '--unknown-option'.");
    }

    [Test]
    public async Task Track_SeveralParseErrorsUnderJson_PutsOnePerLine()
    {
        var (_, stdout, _) = await OdyCli.InvokeAsync("track", "--bad-one", "--bad-two", "--json");

        await AssertErrorObjectAsync(
            stdout,
            "track",
            "invalid-usage",
            "Unrecognized command or argument '--bad-one'.\nUnrecognized command or argument '--bad-two'.");
    }

    [Test]
    [Arguments("--json-pretty")]
    [Arguments("--json", "--json-pretty")]
    public async Task Track_ParseErrorUnderJsonPretty_PrintsOneIndentedObject(params string[] flags)
    {
        var (_, stdout, _) = await OdyCli.InvokeAsync(["track", "--unknown-option", .. flags]);

        await Assert.That(stdout).Contains("\n  \"error\": {");
        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("command").GetString()).IsEqualTo("track")
            .Because("both flags share one action, which prints the object once");
    }

    [Test]
    public async Task UnknownCommandUnderJson_NamesTheRootAndSkipsTypoSuggestions()
    {
        var (_, stdout, _) = await OdyCli.InvokeAsync("scna", "--json");

        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("command").GetString()).IsEqualTo("ody");
        await Assert.That(document.RootElement.GetProperty("error").GetProperty("code").GetString())
            .IsEqualTo("invalid-usage");
    }

    [Test]
    public async Task Track_HelpUnderJson_StillPrintsTheHelpJson()
    {
        var (exit, stdout, _) = await OdyCli.InvokeAsync("track", "--help", "--json");

        await Assert.That(exit).IsEqualTo(ExitCodes.Success);
        using var document = JsonDocument.Parse(stdout);
        await Assert.That(document.RootElement.GetProperty("name").GetString()).IsEqualTo("track");
    }

    [Test]
    public async Task Failure_UnderJsonPretty_PrintsTheObjectIndented()
    {
        var (_, stdout, _) = await OdyCli.InvokeAsync(
            "report", "show", "--identifier", "NoSuch.Package", "--path", _temp.Root, "--json-pretty");

        await Assert.That(stdout).Contains("\n  \"error\": {");
    }

    [Test]
    public async Task Failure_WithoutJson_LeavesStdoutEmpty()
    {
        var missing = Path.Combine(_temp.Root, "no-such");

        var (reportExit, reportStdout, reportStderr) = await OdyCli.InvokeAsync(
            "report", "show", "--identifier", "NoSuch.Package", "--ecosystem", "nuget", "--path", _temp.Root);
        var (discoverExit, discoverStdout, discoverStderr) = await OdyCli.InvokeAsync("discover", "--path", missing);

        await Assert.That(reportExit).IsEqualTo(ExitCodes.NotFound);
        await Assert.That(reportStdout).IsEmpty();
        await Assert.That(reportStderr).EndsWith("ody report show: no change report matches the given scope.\n");
        await Assert.That(discoverExit).IsEqualTo(ExitCodes.InvalidUsage);
        await Assert.That(discoverStdout).IsEmpty();
        await Assert.That(discoverStderr)
            .IsEqualTo($"ody discover: path '{missing}' does not exist or is not a directory.\n");
    }

    [Test]
    public async Task Track_UnknownOptionWithoutJson_StillPrintsHelp()
    {
        var (_, stdout, stderr) = await OdyCli.InvokeAsync("track", "--unknown-option");

        await Assert.That(stdout).Contains("Usage:");
        await Assert.That(stderr).Contains("Unrecognized command or argument '--unknown-option'.");
    }

    private static async Task AssertErrorObjectAsync(string stdout, string command, string code, string message)
    {
        await Assert.That(stdout.TrimEnd().Split('\n')).Count().IsEqualTo(1)
            .Because("--json prints one compact object and nothing else");
        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo(command);
        await Assert.That(root.GetProperty("error").GetProperty("code").GetString()).IsEqualTo(code);
        await Assert.That(root.GetProperty("error").GetProperty("message").GetString()).IsEqualTo(message);
    }
}
