using Microsoft.Extensions.Logging;
using Odyssey.OpenCli.Output;
using Odyssey.OpenCli.Skills;
using Odyssey.Tests.Common;

namespace Odyssey.OpenCli.Tests.Skills;

public sealed class SkillsInstallCommandHandlerTests : IDisposable
{
    private readonly string _blocker = Path.Combine(Path.GetTempPath(), "odyssey-skills-blocker-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => File.Delete(_blocker);

    [Test]
    public async Task RunAsync_WhenTheSkillsFolderCannotBeWritten_LogsTheExceptionAtInformation()
    {
        File.WriteAllText(_blocker, "a file where the skills folder's parent should be");
        var logger = new CapturingLogger<SkillsInstallCommandHandler>();
        var error = new StringWriter();
        var context = new OutputContext(
            Out: new StringWriter(), Error: error, Format: OutputFormat.Text, Pretty: false, Color: false,
            Interactive: false);

        var exit = await new SkillsInstallCommandHandler(logger)
            .RunAsync(Path.Combine(_blocker, "skills"), force: false, context, CancellationToken.None);

        await Assert.That(exit).IsEqualTo(ExitCodes.IoError);
        var entry = logger.Entries.Single(e => e.Exception is not null);
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Information)
            .Because("the stderr line is the user's; the log, at Information, carries the exception to --verbose and export");
    }
}
