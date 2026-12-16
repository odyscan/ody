using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Odyssey.OpenCli.Logging;

/// <summary>
/// One command's log: a file opened at the first line it keeps, plus a copy on stderr under <c>--verbose</c>.
/// It counts warnings and errors for the closing line. A warning already logged in this run drops to Debug.
/// The folder is read at the first line, since <c>discover</c> creates the workspace mid-run.
/// </summary>
internal sealed partial class RunLog(Func<string> directory, string command, bool verbose, TextWriter stderr, TimeProvider clock)
    : ILoggerProvider
{
    public const int KeptFiles = 10;

    private const string Extension = ".log";

    private readonly Lock _gate = new();
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private readonly TextWriter _echo = verbose ? stderr : TextWriter.Null;
    private StreamWriter? _file;
    private bool _disposed;

    public LogLevel MinimumLevel { get; } = verbose ? LogLevel.Debug : LogLevel.Information;

    /// <summary>The file's absolute path, or <c>null</c> while nothing was written.</summary>
    public string? FilePath { get; private set; }

    /// <summary>The path relative to the current folder when the file is under it, else absolute.</summary>
    public string DisplayPath => FilePath is null ? string.Empty : RelativeToCurrentDirectory(FilePath);

    public int Warnings { get; private set; }

    public int Errors { get; private set; }

    public ILogger CreateLogger(string categoryName) => new RunLogger(this, categoryName);

    /// <summary>The line that points to the file, or empty when the run logged no warning or error.</summary>
    public string ClosingLine()
    {
        string[] counts =
        [
            .. Errors > 0 ? [Plural(Errors, "error")] : Array.Empty<string>(),
            .. Warnings > 0 ? [Plural(Warnings, "warning")] : Array.Empty<string>(),
        ];
        var summary = string.Join(", ", counts);
        return (counts.Length, FilePath) switch
        {
            (0, _) => string.Empty,
            (_, null) => summary,
            _ => $"{summary} → {DisplayPath}",
        };
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            try
            {
                _file?.Dispose();
            }
            catch (IOException ex)
            {
                Abandon(ex);
            }

            _file = null;
        }
    }

    internal void Write(LogLevel level, string category, string message, Exception? exception)
    {
        lock (_gate)
        {
            var shown = level == LogLevel.Warning && !_warned.Add(message) ? LogLevel.Debug : level;
            if (_disposed || shown < MinimumLevel)
            {
                return;
            }

            Count(shown);
            var line = $"{clock.GetLocalNow():HH:mm:ss.fff} {shown} {category}: {message}";
            var text = exception is null ? line : $"{line}{Environment.NewLine}{exception}";
            WriteToFile(text);
            _echo.WriteLine(text);
        }
    }

    /// <summary>A log that cannot be written must not fail the command, so the run goes on without a file.</summary>
    private void WriteToFile(string text)
    {
        try
        {
            (_file ??= Open()).WriteLine(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Abandon(ex);
        }
    }

    /// <summary>
    /// Says once on stderr that the log stopped, since the closing line can no longer point to all of it. The
    /// failed writer is left to its finalizer: disposing it would flush, and fail, again.
    /// </summary>
    private void Abandon(Exception ex)
    {
        if (_file != StreamWriter.Null)
        {
            _file = StreamWriter.Null;
            stderr.WriteLine($"The log file could not be written: {ex.Message}");
        }
    }

    private void Count(LogLevel level)
    {
        if (level == LogLevel.Warning)
        {
            Warnings++;
        }
        else if (level > LogLevel.Warning)
        {
            Errors++;
        }
    }

    private StreamWriter Open()
    {
        var folder = Directory.CreateDirectory(directory()).FullName;
        Prune(folder);
        var stem = $"{command.Replace(' ', '-')}-{clock.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        for (var attempt = 1; ; attempt++)
        {
            var path = Path.Combine(folder, attempt == 1 ? stem + Extension : $"{stem}-{attempt}{Extension}");
            if (TryCreateNew(path) is { } stream)
            {
                FilePath = path;
                return new StreamWriter(stream) { AutoFlush = true };
            }
        }
    }

    /// <summary>Null when another run took <paramref name="path"/> first, in the same second.</summary>
    private static FileStream? TryCreateNew(string path)
    {
        try
        {
            return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        }
        catch (IOException) when (File.Exists(path))
        {
            return null;
        }
    }

    /// <summary>
    /// Leaves room for this run's file among the <see cref="KeptFiles"/> newest. A cloned repository can point
    /// <c>.ody/logs</c> anywhere, so only regular files named the way ody names its logs are deleted.
    /// </summary>
    private static void Prune(string folder)
    {
        var stale = new DirectoryInfo(folder).GetFiles("*" + Extension)
            .Where(f => f.LinkTarget is null && OwnFileName().IsMatch(f.Name))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Skip(KeptFiles - 1);
        foreach (var file in stale)
        {
            TryDelete(file);
        }
    }

    private static void TryDelete(FileInfo file)
    {
        try
        {
            file.Delete();
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
    }

    private static string RelativeToCurrentDirectory(string path)
    {
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, path);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative;
    }

    [GeneratedRegex(@"^[a-z]+(-[a-z]+)*-\d{8}-\d{6}(-\d+)?\.log$", RegexOptions.CultureInvariant)]
    private static partial Regex OwnFileName();

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
