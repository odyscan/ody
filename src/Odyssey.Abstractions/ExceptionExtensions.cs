namespace Odyssey.Abstractions;

public static class ExceptionExtensions
{
    extension(Exception exception)
    {
        /// <summary>
        /// The work failed, rather than the caller cancelling it. Gated on the caller's token, not the type: HttpClient
        /// raises its own timeout as a <see cref="TaskCanceledException"/>, which is a failure.
        /// </summary>
        public bool IsFailureNotCancellation(CancellationToken cancellationToken) =>
            !cancellationToken.IsCancellationRequested;
    }
}
