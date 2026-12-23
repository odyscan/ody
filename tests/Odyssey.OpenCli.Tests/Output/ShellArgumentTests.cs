using Odyssey.ConsoleUi.Parsing;
using Odyssey.OpenCli.Output;

namespace Odyssey.OpenCli.Tests.Output;

public sealed class ShellArgumentTests
{
    [Test]
    [Arguments("../other", "../other")]
    [Arguments("/home/me/my repo", "\"/home/me/my repo\"")]
    [Arguments("~/repo", "\"~/repo\"")]
    [Arguments("@scope/repo", "\"@scope/repo\"")]
    [Arguments("/tmp/$(id)'s", @"'/tmp/$(id)'\''s'")]
    [Arguments("/tmp/a\nb", null)]
    public async Task ToShellArgument_Posix_IsLiteral(string path, string? expected)
    {
        await Assert.That(path.ToShellArgument(windows: false)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(@"C:\repos\other", "C:/repos/other")]
    [Arguments(@"C:\", "C:/")]
    [Arguments(@"C:\my repos\other\", "\"C:/my repos/other/\"")]
    [Arguments(@"\\server\share", "//server/share")]
    [Arguments(@"C:\it's (new) & more", "\"C:/it's (new) & more\"")]
    [Arguments(@"C:\$(calc)", null)]
    [Arguments(@"C:\$env:TEMP", null)]
    [Arguments(@"C:\a`b", null)]
    [Arguments(@"C:\%TEMP%", null)]
    [Arguments(@"C:\a!b", null)]
    [Arguments("C:\\a\u201d; calc", null)]
    [Arguments("C:\\a\nb", null)]
    public async Task ToShellArgument_Windows_IsLiteralInEveryShellOrNull(string path, string? expected)
    {
        await Assert.That(path.ToShellArgument(windows: true)).IsEqualTo(expected);
    }

    [Test]
    [Arguments("/tmp/other")]
    [Arguments(@"C:\repos\other")]
    [Arguments("/tmp/my repo")]
    [Arguments("/tmp/$(id)'s")]
    [Arguments("/tmp/a \"b\"")]
    public async Task ToOdyShellArgument_IsReadBackAsTheSamePath(string path)
    {
        await Assert.That(ArgTokenizer.Split($"scan --path {path.ToOdyShellArgument()}")).IsEquivalentTo(["scan", "--path", path]);
    }

    [Test]
    [Arguments("/tmp/a\"b's")]
    [Arguments("/tmp/a\nb")]
    public async Task ToOdyShellArgument_PathItCannotRead_IsNull(string path)
    {
        await Assert.That(path.ToOdyShellArgument()).IsNull();
    }
}
