using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Odyssey.OpenCli.Output;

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

    private const string FilePrefix = "ody-";

    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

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
            .. new[]
            {
                Counted.IfAny(Errors, "error") is { } errors ? stderr.Inked(errors, Ink.Error) : null,
                Counted.IfAny(Warnings, "warning") is { } warnings ? stderr.Inked(warnings, Ink.Warning) : null,
            }.OfType<string>(),
        ];
        var summary = string.Join(", ", counts);
        return (counts.Length, FilePath) switch
        {
            (0, _) => string.Empty,
            (_, null) => summary,
            _ => $"{summary} → {stderr.Inked(DisplayPath, Ink.Dim)}",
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
        var folder = OperatingSystem.IsWindows()
            ? Directory.CreateDirectory(directory())
            : Directory.CreateDirectory(directory(), OwnerOnly | UnixFileMode.UserExecute);
        Prune(folder);
        var stem = $"{FilePrefix}{command.Replace(' ', '-')}-{clock.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        for (var attempt = 1; ; attempt++)
        {
            var path = Path.Combine(folder.FullName, attempt == 1 ? stem + Extension : $"{stem}-{attempt}{Extension}");
            if (TryCreateNew(path) is { } stream)
            {
                FilePath = path;
                return new StreamWriter(stream) { AutoFlush = true };
            }
        }
    }

    /// <summary>
    /// Null when another run took <paramref name="path"/> first, in the same second. Only the owner may read the
    /// file, since it keeps URLs and exception text.
    /// </summary>
    private static FileStream? TryCreateNew(string path)
    {
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.Read };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = OwnerOnly;
            }

            return new FileStream(path, options);
        }
        catch (IOException) when (File.Exists(path))
        {
            return null;
        }
    }

    /// <summary>
    /// Leaves room for this run's file among the <see cref="KeptFiles"/> newest. Only regular files with ody's own
    /// names are deleted, so another tool's logs in the same folder survive.
    /// </summary>
    private void Prune(DirectoryInfo folder)
    {
        var stale = folder.GetFiles(FilePrefix + "*" + Extension)
            .Where(f => f.LinkTarget is null && OwnFileName().IsMatch(f.Name))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Skip(KeptFiles - 1);
        foreach (var file in stale)
        {
            TryDelete(file);
        }
    }

    private void TryDelete(FileInfo file)
    {
        try
        {
            file.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _echo.WriteLine($"An old log file was kept: {ex.Message}");
        }
    }

    private static string RelativeToCurrentDirectory(string path)
    {
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, path);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative;
    }

    [GeneratedRegex(@"^ody-[a-z0-9]+(-[a-z0-9]+)*-\d{8}-\d{6}(-\d+)?\.log$", RegexOptions.CultureInvariant)]
    private static partial Regex OwnFileName();

}
