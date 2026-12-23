using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Orchestration.Scanning.GitHubTokens;
using Odyssey.Tests.Common;

namespace Odyssey.Orchestration.Tests.Scanning.GitHubTokens;

/// <summary>
/// Drives real processes, since a fake cannot show that a deadline stops one or that a failing one stays silent.
/// </summary>
public sealed class GhCliTokenProcessTests
{
    [Test]
    public async Task StartInfoFor_AsksOnlyForTheGithubComToken()
    {
        var startInfo = GhCliToken.StartInfoFor("gh");

        await Assert.That(startInfo.ArgumentList).IsEquivalentTo(
            new[] { "auth", "token", "--hostname", "github.com" })
            .Because("without the hostname flag gh answers for whatever host it is set up for, and a GitHub Enterprise token would be sent to api.github.com");
    }

    [Test]
    public async Task StartInfoFor_UsesNoShellAndNotTheScannedDirectory()
    {
        var startInfo = GhCliToken.StartInfoFor("gh");

        await Assert.That(startInfo.UseShellExecute).IsFalse();
        await Assert.That(startInfo.RedirectStandardOutput).IsTrue();
        await Assert.That(startInfo.RedirectStandardError).IsTrue();
        await Assert.That(startInfo.WorkingDirectory).IsNotEqualTo(Environment.CurrentDirectory);
        await Assert.That(startInfo.WorkingDirectory).IsNotEmpty();
    }

    [Test]
    public async Task TokenFrom_ExitZeroWithAToken_IsTrimmed()
    {
        var token = GhCliToken.TokenFrom(0, "gho_abc\n", string.Empty, null);

        await Assert.That(token).IsEqualTo("gho_abc");
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("\n")]
    public async Task TokenFrom_ExitZeroWithNoOutput_IsNull(string output)
    {
        var token = GhCliToken.TokenFrom(0, output, string.Empty, null);

        await Assert.That(token).IsNull()
            .Because("an empty string would read as a token to anything that only checks for null");
    }

    [Test]
    public async Task TokenFrom_NonZeroExit_IsNullEvenWhenSomethingWasPrinted()
    {
        var token = GhCliToken.TokenFrom(1, "gho_abc", "not logged in", null);

        await Assert.That(token).IsNull();
    }

    [Test]
    public async Task TokenFrom_NonZeroExit_LogsTheFirstStderrLineAtDebug()
    {
        var logger = new CapturingLogger();

        GhCliToken.TokenFrom(1, string.Empty, "gh: not logged in\nRun gh auth login\n", logger);

        var line = logger.Messages(LogLevel.Debug).Single();
        await Assert.That(line).Contains("gh: not logged in")
            .Because("a signed-out gh is not our error, so debug level, but the log must still say why the scan is anonymous");
        await Assert.That(line).DoesNotContain("Run gh auth login");
    }

    [Test]
    public async Task RunAsync_ExitZero_ReturnsWhatTheProcessPrinted()
    {
        var token = await GhCliToken.RunAsync(Prints("gho_from_process"), null, CancellationToken.None);

        await Assert.That(token).IsEqualTo("gho_from_process");
    }

    [Test]
    public async Task RunAsync_NonZeroExit_IsNull()
    {
        var token = await GhCliToken.RunAsync(ExitsWith(3), null, CancellationToken.None);

        await Assert.That(token).IsNull();
    }

    [Test]
    public async Task RunAsync_ProcessThatOutlivesTheDeadline_StopsWaitingAndKillsIt()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        var elapsed = Stopwatch.StartNew();

        await Assert.That(async () => await GhCliToken.RunAsync(SleepsForever(), null, deadline.Token))
            .Throws<OperationCanceledException>();

        await Assert.That(elapsed.Elapsed).IsLessThan(TimeSpan.FromSeconds(15))
            .Because("the sleeper runs for 30s, so a prompt return means the run did not wait past the token");
    }

    [Test]
    public async Task RunAsync_ProcessThatOutlivesTheDeadline_IsKilled()
    {
        SkipOnWindows();
        using var directory = new TempRepo();
        var pidFile = Path.Combine(directory.Root, "pid");
        using var deadline = new CancellationTokenSource();

        var writePidNeverHalfWritten = $"echo $$ > '{pidFile}.tmp' && mv '{pidFile}.tmp' '{pidFile}'";
        var run = GhCliToken.RunAsync(Shell($"{writePidNeverHalfWritten} && exec sleep 30"), null, deadline.Token);
        var pid = await ReadPidAsync(pidFile);
        await deadline.CancelAsync();

        await Assert.That(async () => await run).Throws<OperationCanceledException>();
        await Assert.That(await HasExitedAsync(pid)).IsTrue();
    }

    [Test]
    public async Task ReadAsync_GhOnThePath_ReturnsItsToken()
    {
        SkipOnWindows();
        using var bin = new TempRepo();
        await WriteGhAsync(bin, "good", "echo gho_from_path");

        var logger = new CapturingLogger();

        var token = await ReadAsync(SearchPath(bin, "good"), logger);

        await Assert.That(token).IsEqualTo("gho_from_path").Because(LoggedBy(logger));
    }

    [Test]
    public async Task ReadAsync_GhThatCannotLaunch_TriesTheNextOneOnThePath()
    {
        SkipOnWindows();
        using var bin = new TempRepo();
        bin.Write("broken/gh", "#!/bin/sh\necho gho_never\n");
        await WriteGhAsync(bin, "good", "echo gho_from_path");

        var logger = new CapturingLogger();

        var token = await ReadAsync(SearchPath(bin, "broken", "good"), logger);

        await Assert.That(token).IsEqualTo("gho_from_path").Because(LoggedBy(logger));
    }

    [Test]
    public async Task ReadAsync_GhSlowerThanTheDeadline_IsNullAndSaysWhy()
    {
        SkipOnWindows();
        using var bin = new TempRepo();
        await WriteGhAsync(bin, "slow", "sleep 10; echo gho_too_late");
        await WriteGhAsync(bin, "good", "echo gho_from_path");
        var logger = new CapturingLogger();

        var token = await GhCliToken.ReadAsync(
            SearchPath(bin, "slow", "good"), TimeSpan.FromMilliseconds(250), null, logger, CancellationToken.None);

        await Assert.That(token).IsNull()
            .Because("one deadline covers the whole search, so the later gh is not tried either");
        await Assert.That(logger.Messages(LogLevel.Debug).Any(m => m.Contains("did not answer"))).IsTrue();
    }

    [Test]
    public async Task ReadAsync_CallerCancels_Throws()
    {
        SkipOnWindows();
        using var bin = new TempRepo();
        await WriteGhAsync(bin, "good", "echo gho_from_path");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.That(async () => await GhCliToken.ReadAsync(
                SearchPath(bin, "good"), TimeSpan.FromSeconds(30), null, null, cancelled.Token))
            .Throws<OperationCanceledException>();
    }

    private static Task<string?> ReadAsync(string searchPath, CapturingLogger logger) =>
        GhCliToken.ReadAsync(searchPath, TimeSpan.FromSeconds(30), null, logger, CancellationToken.None);

    private static string LoggedBy(CapturingLogger logger) =>
        "GhCliToken logged: " + string.Join(" | ", logger.Entries.Select(e => $"{e.Message} {e.Exception?.Message}"));

    private static void SkipOnWindows()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip.Test("Uses shell scripts as gh, which Windows cannot launch without a shell.");
        }
    }

    /// <summary>
    /// Another process writes the script. A process that a parallel test starts can inherit a file this one is writing,
    /// and Linux refuses to run a file that is open for writing ("Text file busy").
    /// </summary>
    private static async Task WriteGhAsync(TempRepo bin, string directory, string script)
    {
        var source = bin.Write($"{directory}/gh.txt", $"#!/bin/sh\n{script}\n");
        var gh = Path.Combine(bin.Root, directory, "gh");

        using var copy = Process.Start(Shell($"cp '{source}' '{gh}' && chmod u+x '{gh}'"))!;
        await copy.WaitForExitAsync();

        await Assert.That(copy.ExitCode).IsEqualTo(0);
    }

    private static string SearchPath(TempRepo bin, params string[] directories) =>
        string.Join(Path.PathSeparator, directories.Select(d => Path.Combine(bin.Root, d)));

    private static async Task<int> ReadPidAsync(string pidFile)
    {
        for (var attempt = 0; attempt < 200 && !File.Exists(pidFile); attempt++)
        {
            await Task.Delay(50);
        }

        return int.Parse(await File.ReadAllTextAsync(pidFile));
    }

    private static async Task<bool> HasExitedAsync(int pid)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited)
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return true;
            }

            await Task.Delay(50);
        }

        return false;
    }

    private static ProcessStartInfo Prints(string text) =>
        Shell(OperatingSystem.IsWindows() ? $"echo {text}" : $"echo {text}");

    private static ProcessStartInfo ExitsWith(int exitCode) =>
        Shell(OperatingSystem.IsWindows() ? $"exit {exitCode}" : $"exit {exitCode}");

    private static ProcessStartInfo SleepsForever() =>
        Shell(OperatingSystem.IsWindows() ? "ping -n 31 127.0.0.1" : "sleep 30");

    /// <summary>Redirected as StartInfoFor does, so these tests run the same drain-and-wait path gh does.</summary>
    private static ProcessStartInfo Shell(string command)
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", command } }
            : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", command } };

        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;
        return startInfo;
    }
}
