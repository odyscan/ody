using System.Security;
using Microsoft.Extensions.Logging;

namespace Odyssey.OpenCli.Commands;

/// <summary>The <c>--path</c> handling shared by every workspace command.</summary>
internal static class WorkspacePathResolver
{
    /// <summary>
    /// Resolves the <c>--path</c> value to an absolute directory; a blank path means the current directory. On
    /// failure puts the reason in <paramref name="problem"/> and returns <c>false</c>. A path that passed
    /// <see cref="Directory.Exists(string)"/> can still make <see cref="Path.GetFullPath(string)"/> throw.
    /// </summary>
    public static bool TryResolve(
        string commandName,
        string? requestedPath,
        ILogger logger,
        out string repositoryRoot,
        out string problem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandName);
        problem = string.Empty;

        var resolved = string.IsNullOrWhiteSpace(requestedPath)
            ? Environment.CurrentDirectory
            : requestedPath;

        if (!Directory.Exists(resolved))
        {
            problem = $"path '{resolved}' does not exist or is not a directory.";
            repositoryRoot = string.Empty;
            return false;
        }

        try
        {
            repositoryRoot = Path.GetFullPath(resolved);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException or SecurityException)
        {
            logger.LogInformation(ex, "ody {Command}: the path is not valid.", commandName);
            problem = $"path '{resolved}' is not valid: {ex.Message}";
            repositoryRoot = string.Empty;
            return false;
        }
    }
}
