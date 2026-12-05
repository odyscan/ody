using System.Diagnostics;

namespace Odyssey.Tests.Common;

/// <summary>
/// A throwaway directory tree under the temp path, deleted on dispose. It can fake a large file and
/// plant links for the file walks that must refuse them.
/// </summary>
public sealed class TempRepo : IDisposable
{
    private readonly List<string> _links = [];

    public string Root { get; } = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "ody-test-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>Writes the file and returns its absolute path.</summary>
    public string Write(string relativePath, string content)
    {
        var full = PrepareFullPath(relativePath);
        File.WriteAllText(full, content);
        return full;
    }

    /// <summary>
    /// Creates a file of exactly <paramref name="length"/> bytes without writing them, for size limits
    /// that only read <see cref="FileInfo.Length"/>. A multi-megabyte case costs no memory or disk time.
    /// </summary>
    public string WriteOfLength(string relativePath, long length)
    {
        var full = PrepareFullPath(relativePath);

        using (var stream = new FileStream(full, FileMode.Create, FileAccess.Write))
        {
            stream.SetLength(length);
        }

        return full;
    }

    /// <summary>Creates a directory link to <paramref name="target"/> and returns its absolute path.</summary>
    /// <remarks>
    /// Windows gets a junction: a symbolic link there needs elevation or Developer Mode. A junction needs
    /// neither and carries the same <see cref="FileAttributes.ReparsePoint"/> flag the walks check.
    /// </remarks>
    public string Link(string relativePath, string target)
    {
        var full = PrepareFullPath(relativePath);

        if (OperatingSystem.IsWindows())
        {
            CreateJunction(full, target);
        }
        else
        {
            Directory.CreateSymbolicLink(full, target);
        }

        _links.Add(full);
        return full;
    }

    /// <summary>Creates a file symbolic link to <paramref name="target"/>; false when the platform refused.</summary>
    /// <remarks>
    /// Files have no junction, and a hard link is no reparse point, so on Windows this needs elevation or
    /// Developer Mode. On Linux it always works.
    /// </remarks>
    public bool TryLinkFile(string relativePath, string target)
    {
        var full = PrepareFullPath(relativePath);

        try
        {
            File.CreateSymbolicLink(full, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        Unlink();
        TryDelete(() => Directory.Delete(Root, recursive: true));
    }

    /// <summary>Runs before the tree delete, since a recursive delete that meets a junction throws.</summary>
    private void Unlink()
    {
        foreach (var link in _links)
        {
            TryDelete(() => Directory.Delete(link));
        }
    }

    private string PrepareFullPath(string relativePath)
    {
        var full = Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return full;
    }

    /// <summary>
    /// Best-effort, and silent on purpose: a leftover temp tree costs disk, while throwing from
    /// <see cref="Dispose"/> would hide the real test result. There is no logger to warn on.
    /// </summary>
    private static void TryDelete(Action delete)
    {
        try { delete(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Passes paths through <see cref="ProcessStartInfo.ArgumentList"/>, so a quote or <c>&amp;</c> in a path can't
    /// break out of hand-made quoting. Reads both redirected pipes before the wait, so a full pipe cannot block the
    /// exit.
    /// </summary>
    private static void CreateJunction(string link, string target)
    {
        var startInfo = new ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/c", "mklink", "/J", link, target },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start cmd.exe to create a junction.");

        var stdErr = process.StandardError.ReadToEndAsync();
        var stdOut = process.StandardOutput.ReadToEndAsync();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            throw new IOException(
                $"mklink /J failed with exit code {process.ExitCode}: {stdErr.GetAwaiter().GetResult().Trim()}");
        }

        stdOut.GetAwaiter().GetResult();
    }
}
