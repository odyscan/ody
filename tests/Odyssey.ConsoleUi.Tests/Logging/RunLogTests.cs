using Microsoft.Extensions.Logging;
using Odyssey.ConsoleUi.Logging;
using Odyssey.Tests.Common;

namespace Odyssey.ConsoleUi.Tests.Logging;

public sealed class RunLogTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 15, 0, TimeSpan.Zero);

    private readonly TempRepo _temp = new();
    private readonly StringWriter _stderr = new();

    private string LogDirectory => Path.Combine(_temp.Root, "logs");

    public void Dispose() => _temp.Dispose();

    private RunLog Create(bool verbose = false, DateTimeOffset? now = null) =>
        new(() => LogDirectory, "ody report list", verbose, _stderr, new FakeTimeProvider(now ?? Now));

    private static string ReadLog(RunLog log)
    {
        log.Dispose();
        return File.ReadAllText(log.FilePath!);
    }

    [Test]
    public async Task Log_Default_WritesInformationToTheFileAndNothingToStderr()
    {
        var log = Create();
        var logger = log.CreateLogger("Odyssey.Probe");

        logger.LogInformation("found notes");
        logger.LogDebug("asked the source");

        var text = ReadLog(log);
        await Assert.That(text).Contains("found notes");
        await Assert.That(text).DoesNotContain("asked the source");
        await Assert.That(_stderr.ToString()).IsEmpty();
    }

    [Test]
    public async Task Log_Verbose_WritesDebugToTheFileAndStderr()
    {
        var log = Create(verbose: true);

        log.CreateLogger("Odyssey.Probe").LogDebug("asked the source");

        await Assert.That(ReadLog(log)).Contains("asked the source");
        await Assert.That(_stderr.ToString()).Contains("asked the source");
    }

    [Test]
    public async Task Log_NamesTheFileAfterTheCommandAndTheTime()
    {
        var log = Create();

        log.CreateLogger("Odyssey.Probe").LogInformation("hello");
        log.Dispose();

        await Assert.That(Path.GetFileName(log.FilePath)).IsEqualTo($"ody-report-list-{Now.ToLocalTime():yyyyMMdd-HHmmss}.log");
    }

    [Test]
    public async Task Log_NothingLogged_CreatesNoFile()
    {
        var log = Create();

        log.CreateLogger("Odyssey.Probe").LogDebug("below the level");
        log.Dispose();

        await Assert.That(log.FilePath).IsNull();
        await Assert.That(Directory.Exists(LogDirectory)).IsFalse();
    }

    [Test]
    public async Task Log_SameWarningTwice_CountsAndShowsItOnce()
    {
        var log = Create();
        var logger = log.CreateLogger("Odyssey.Probe");

        logger.LogWarning("Not sending the credential to '{Host}'.", "feed.corp");
        logger.LogWarning("Not sending the credential to '{Host}'.", "feed.corp");
        logger.LogWarning("Not sending the credential to '{Host}'.", "other.corp");

        var text = ReadLog(log);
        await Assert.That(log.Warnings).IsEqualTo(2);
        await Assert.That(text.Split("feed.corp").Length - 1).IsEqualTo(1)
            .Because("a warning is a fact about a source, worth saying once per run");
    }

    [Test]
    public async Task Log_SameErrorTwice_CountsAndKeepsBoth()
    {
        var log = Create();
        var logger = log.CreateLogger("Odyssey.Probe");

        logger.LogWarning("broke");
        logger.LogError("broke");
        logger.LogError("broke");

        var text = ReadLog(log);
        await Assert.That(log.Errors).IsEqualTo(2).Because("only a repeated warning is noise; each error is its own failure");
        await Assert.That(text.Split("Error Odyssey.Probe: broke").Length - 1).IsEqualTo(2);
    }

    [Test]
    public async Task ClosingLine_NoWarnings_IsEmpty()
    {
        var log = Create();

        log.CreateLogger("Odyssey.Probe").LogInformation("hello");
        log.Dispose();

        await Assert.That(log.ClosingLine()).IsEmpty();
    }

    [Test]
    public async Task ClosingLine_WarningsAndErrors_CountsThemAndPointsToTheFile()
    {
        var log = Create();
        var logger = log.CreateLogger("Odyssey.Probe");

        logger.LogWarning("first");
        logger.LogWarning("second");
        logger.LogError("broke");
        log.Dispose();

        await Assert.That(log.ClosingLine()).IsEqualTo($"1 error, 2 warnings → {log.DisplayPath}");
    }

    [Test]
    public async Task ClosingLine_OneWarning_IsSingular()
    {
        var log = Create();

        log.CreateLogger("Odyssey.Probe").LogWarning("first");
        log.Dispose();

        await Assert.That(log.ClosingLine()).StartsWith("1 warning →");
    }

    [Test]
    public async Task Log_KeepsTheLastTenFiles()
    {
        for (var run = 0; run < RunLog.KeptFiles + 2; run++)
        {
            var log = Create(now: Now.AddMinutes(run));
            log.CreateLogger("Odyssey.Probe").LogInformation("run {Run}", run);
            log.Dispose();
            File.SetLastWriteTimeUtc(log.FilePath!, Now.AddMinutes(run).UtcDateTime);
        }

        var kept = Directory.GetFiles(LogDirectory).Select(Path.GetFileName).Order().ToList();
        await Assert.That(kept.Count).IsEqualTo(RunLog.KeptFiles);
        await Assert.That(kept[0]).IsEqualTo($"ody-report-list-{Now.AddMinutes(2).ToLocalTime():yyyyMMdd-HHmmss}.log");
    }

    [Test]
    public async Task Log_PrunesOnlyItsOwnFiles()
    {
        Directory.CreateDirectory(LogDirectory);
        var foreign = Path.Combine(LogDirectory, "backup-20261201-101500.log");
        File.WriteAllText(foreign, "not ody's");
        File.SetLastWriteTimeUtc(foreign, Now.AddDays(-1).UtcDateTime);
        var target = Path.Combine(_temp.Root, "target.log");
        File.WriteAllText(target, "not ody's either");
        var link = Path.Combine(LogDirectory, "ody-scan-20261201-101500.log");
        File.CreateSymbolicLink(link, target);
        File.SetLastWriteTimeUtc(target, Now.AddDays(-1).UtcDateTime);

        for (var run = 0; run < RunLog.KeptFiles + 1; run++)
        {
            var log = Create(now: Now.AddMinutes(run));
            log.CreateLogger("Odyssey.Probe").LogInformation("run {Run}", run);
            log.Dispose();
        }

        await Assert.That(File.Exists(foreign)).IsTrue()
            .Because("another tool's file can share the name shape, so ody's own files start with 'ody-'");
        await Assert.That(File.Exists(link)).IsTrue().Because("a link may point at anything, so pruning leaves it");
    }

    [Test]
    public async Task Log_CommandWithDigits_IsPrunedToo()
    {
        for (var run = 0; run < RunLog.KeptFiles + 1; run++)
        {
            var log = new RunLog(
                () => LogDirectory, "ody v2 check", verbose: false, _stderr, new FakeTimeProvider(Now.AddMinutes(run)));
            log.CreateLogger("Odyssey.Probe").LogInformation("run {Run}", run);
            log.Dispose();
            File.SetLastWriteTimeUtc(log.FilePath!, Now.AddMinutes(run).UtcDateTime);
        }

        await Assert.That(Directory.GetFiles(LogDirectory).Length).IsEqualTo(RunLog.KeptFiles);
    }

    [Test]
    public async Task Log_AnotherTool_NamesAndPrunesOnlyItsOwnFiles()
    {
        var odyRun = Create();
        odyRun.CreateLogger("Odyssey.Probe").LogInformation("ody's run");
        odyRun.Dispose();
        File.SetLastWriteTimeUtc(odyRun.FilePath!, Now.AddDays(-1).UtcDateTime);

        string? last = null;
        for (var run = 0; run < RunLog.KeptFiles + 1; run++)
        {
            var log = new RunLog(
                () => LogDirectory, "odyssey scan", verbose: false, _stderr, new FakeTimeProvider(Now.AddMinutes(run)));
            log.CreateLogger("Odyssey.Probe").LogInformation("run {Run}", run);
            log.Dispose();
            last = log.FilePath;
        }

        var lastTime = Now.AddMinutes(RunLog.KeptFiles).ToLocalTime();
        await Assert.That(Path.GetFileName(last)).IsEqualTo($"odyssey-scan-{lastTime:yyyyMMdd-HHmmss}.log");
        await Assert.That(File.Exists(odyRun.FilePath)).IsTrue();
        await Assert.That(Directory.GetFiles(LogDirectory, "odyssey-*").Length).IsEqualTo(RunLog.KeptFiles);
    }

    [Test]
    [Arguments("ody-admin scan")]
    [Arguments("scan")]
    [Arguments("Ody scan")]
    [Arguments("../ody scan")]
    public async Task New_ToolNameNotLowercaseLettersAndDigits_Throws(string command)
    {
        await Assert.That(() => new RunLog(() => LogDirectory, command, verbose: false, _stderr, TimeProvider.System))
            .Throws<ArgumentException>()
            .Because("with a hyphen, 'ody' would prune 'ody-admin' logs as its own");
    }

    [Test]
    public async Task Log_OnlyTheOwnerMayReadIt()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var log = Create();
        log.CreateLogger("Odyssey.Probe").LogInformation("hello");
        log.Dispose();

        await Assert.That(File.GetUnixFileMode(log.FilePath!)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite)
            .Because("the file keeps URLs and exception text across ten runs");
        await Assert.That(File.GetUnixFileMode(LogDirectory))
            .IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Test]
    public async Task Log_SameSecondTwice_WritesTwoFiles()
    {
        var first = Create();
        first.CreateLogger("Odyssey.Probe").LogInformation("one");
        var second = Create();
        second.CreateLogger("Odyssey.Probe").LogInformation("two");
        first.Dispose();
        second.Dispose();

        await Assert.That(second.FilePath).IsNotEqualTo(first.FilePath);
        await Assert.That(File.ReadAllText(second.FilePath!)).Contains("two");
    }

    [Test]
    public async Task Log_FolderCannotBeMade_SaysSoOnceAndCarriesOn()
    {
        var blocker = Path.Combine(_temp.Root, "blocker");
        File.WriteAllText(blocker, "a file where the folder should be");
        var log = new RunLog(
            () => Path.Combine(blocker, "logs"), "ody scan", verbose: false, _stderr, new FakeTimeProvider(Now));
        var logger = log.CreateLogger("Odyssey.Probe");

        logger.LogWarning("first");
        logger.LogWarning("second");
        log.Dispose();

        await Assert.That(_stderr.ToString().Split("could not be written").Length - 1).IsEqualTo(1)
            .Because("without the notice a user follows no arrow and wonders where the log went");
        await Assert.That(log.FilePath).IsNull();
        await Assert.That(log.ClosingLine()).IsEqualTo("2 warnings");
    }

    [Test]
    public async Task Log_AfterDispose_OpensNoFile()
    {
        var log = Create();

        log.Dispose();
        log.CreateLogger("Odyssey.Probe").LogWarning("late");

        await Assert.That(log.FilePath).IsNull();
        await Assert.That(Directory.Exists(LogDirectory)).IsFalse();
    }

    [Test]
    public async Task Log_Exception_WritesItUnderTheLine()
    {
        var log = Create();

        log.CreateLogger("Odyssey.Probe").LogWarning(new InvalidOperationException("boom"), "failed");

        await Assert.That(ReadLog(log)).Contains("System.InvalidOperationException: boom");
    }
}
