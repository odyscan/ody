namespace Odyssey.OpenCli.Commands;

/// <summary>
/// The result of one <see cref="CommandStep"/>: <see cref="Value"/> when <see cref="Failure"/> is <c>null</c>,
/// otherwise the exit code the command returns.
/// </summary>
internal readonly record struct StepResult<T>(int? Failure, T Value)
{
    /// <summary>Whether the step failed; when it did, <paramref name="exitCode"/> is the code to return.</summary>
    public bool Failed(out int exitCode)
    {
        exitCode = Failure.GetValueOrDefault();
        return Failure is not null;
    }
}
