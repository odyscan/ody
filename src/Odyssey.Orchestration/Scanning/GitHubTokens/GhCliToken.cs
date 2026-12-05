using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Odyssey.Abstractions.Discovery;

namespace Odyssey.Orchestration.Scanning.GitHubTokens;

/// <summary>The token from <c>gh auth token</c>, so a developer signed in to <c>gh</c> scans with no setup.</summary>
/// <remarks>
/// Read per run, never stored. The host is pinned to github.com; otherwise <c>gh</c> may answer for a GitHub
/// Enterprise host and that token would be sent to api.github.com.
/// </remarks>
internal static class GhCliToken
{
    /// <summary>The command as log lines name it.</summary>
    internal const string SourceName = "gh auth token";

    /// <summary>Only the real executable on Windows: a <c>.cmd</c> shim would need a shell.</summary>
    internal static string ExecutableFileName { get; } = OperatingSystem.IsWindows() ? "gh.exe" : "gh";

    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The token <c>gh</c> holds for github.com, or <see langword="null"/> when gh is missing, signed out, too
    /// slow or fails: each means an anonymous scan, not an error. <c>PATH</c> entries inside the current directory
    /// or <paramref name="scannedRepository"/> are refused. Only <paramref name="cancellationToken"/> propagates.
    /// </summary>
    internal static Task<string?> ReadAsync(
        RepositoryTrustRoot? scannedRepository = null,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
        => ReadAsync(
            Environment.GetEnvironmentVariable("PATH"), ReadTimeout, scannedRepository, logger, cancellationToken);

    /// <summary>
    /// <see cref="ReadAsync(RepositoryTrustRoot?, ILogger?, CancellationToken)"/> with the search path and
    /// deadline given, so a test can point it at scripts of its own.
    /// </summary>
    internal static async Task<string?> ReadAsync(
        string? searchPath,
        TimeSpan timeout,
        RepositoryTrustRoot? scannedRepository,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        using var deadlineForEveryCandidate = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadlineForEveryCandidate.CancelAfter(timeout);

        var candidates = ResolveAll(
            searchPath,
            scannedRepository,
            File.Exists,
            ExecutableFileName,
            logger);

        foreach (var candidate in candidates)
        {
            try
            {
                return await RunAsync(StartInfoFor(candidate), logger, deadlineForEveryCandidate.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                logger?.LogDebug(
                    "{Source} did not answer within {TimeoutSeconds}s; GitHub enrichment stays anonymous.",
                    SourceName, timeout.TotalSeconds);
                return null;
            }
            catch (Win32Exception ex)
            {
                logger?.LogDebug(
                    ex, "{Path} could not be launched; looking for {Source} further along PATH.",
                    candidate, SourceName);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger?.LogDebug(ex, "{Source} could not be run; GitHub enrichment stays anonymous.", SourceName);
                return null;
            }
        }

        logger?.LogDebug(
            "No runnable {FileName} was found on PATH; GitHub enrichment stays anonymous.", ExecutableFileName);
        return null;
    }

    /// <summary>Every absolute <paramref name="fileName"/> on <paramref name="searchPath"/> that is not refused.</summary>
    /// <remarks>
    /// This makes running <c>gh</c> safe: a scanned repository never chooses what runs. Refused are a relative
    /// entry and one inside <paramref name="scannedRepository"/> or the current directory, which <c>ody scan</c>
    /// scans by default. At worst a real <c>gh</c> is refused and the scan runs anonymously.
    /// </remarks>
    internal static IEnumerable<string> ResolveAll(
        string? searchPath,
        RepositoryTrustRoot? scannedRepository,
        Func<string, bool> fileExists,
        string fileName,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(fileExists);

        if (string.IsNullOrWhiteSpace(searchPath))
        {
            yield break;
        }

        foreach (var entry in searchPath.Split(Path.PathSeparator))
        {
            var unquoted = WithoutShellQuotes(entry);
            if (!Path.IsPathRooted(unquoted))
            {
                continue;
            }

            var directory = FullPathOrNull(unquoted, logger);
            if (directory is null || IsRefused(directory, scannedRepository, logger))
            {
                continue;
            }

            var candidate = Path.Combine(directory, fileName);
            if (fileExists(candidate))
            {
                yield return candidate;
            }
        }
    }

    private static bool IsRefused(string directory, RepositoryTrustRoot? scannedRepository, ILogger? logger)
    {
        if (scannedRepository is not null && directory.IsInsideRepository(scannedRepository.Root, logger))
        {
            logger?.LogDebug(
                "PATH entry {Path} is inside the scanned repository; not using it for {Source}.",
                directory, SourceName);
            return true;
        }

        return directory.IsInsideRepository(Environment.CurrentDirectory, logger);
    }

    private static string WithoutShellQuotes(string pathEntry) => pathEntry.Trim().Trim('"');

    private static string? FullPathOrNull(string path, ILogger? logger)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            logger?.LogDebug(ex, "PATH entry {Path} could not be resolved and was skipped.", path);
            return null;
        }
    }

    /// <summary>
    /// Runs <paramref name="startInfo"/> and reads the token. On cancellation, kills the process before
    /// throwing.
    /// </summary>
    internal static async Task<string?> RunAsync(
        ProcessStartInfo startInfo, ILogger? logger, CancellationToken cancellationToken)
    {
        using var process = Process.Start(startInfo);

        if (process is null)
        {
            return null;
        }

        var standardOutput = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var standardError = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var output = await standardOutput.ConfigureAwait(false);
            var error = await standardError.ConfigureAwait(false);

            return TokenFrom(process.ExitCode, output, error, logger);
        }
        catch (OperationCanceledException)
        {
            Abandon(process, standardOutput, standardError, logger);
            throw;
        }
    }

    /// <summary>
    /// No shell, and the temp folder as working directory: Windows loads DLLs from the working directory,
    /// so it must not be the scanned repository.
    /// </summary>
    internal static ProcessStartInfo StartInfoFor(string executable) =>
        new(executable)
        {
            ArgumentList = { "auth", "token", "--hostname", "github.com" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath(),
        };

    /// <summary>The token in <paramref name="standardOutput"/>, or <see langword="null"/> when blank or on failure.</summary>
    /// <remarks>
    /// <paramref name="standardError"/> goes only to the debug log: a signed-out <c>gh</c> is not our error,
    /// but the log should say why the scan stayed anonymous.
    /// </remarks>
    internal static string? TokenFrom(
        int exitCode, string standardOutput, string standardError, ILogger? logger)
    {
        if (exitCode != 0)
        {
            logger?.LogDebug(
                "{Source} exited {ExitCode} ({Reason}); GitHub enrichment stays anonymous.",
                SourceName, exitCode, FirstLine(standardError));
            return null;
        }

        return string.IsNullOrWhiteSpace(standardOutput) ? null : standardOutput.Trim();
    }

    private static void Abandon(
        Process process, Task<string> standardOutput, Task<string> standardError, ILogger? logger)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            logger?.LogDebug(ex, "{Source} could not be stopped after it timed out.", SourceName);
        }

        Observe(standardOutput);
        Observe(standardError);

        static void Observe(Task read) =>
            _ = read.ContinueWith(
                static finished => _ = finished.Exception,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
    }

    private static string FirstLine(string text)
    {
        var trimmed = text.Trim();
        var newline = trimmed.IndexOfAny(['\r', '\n']);
        return newline < 0 ? trimmed : trimmed[..newline];
    }
}
