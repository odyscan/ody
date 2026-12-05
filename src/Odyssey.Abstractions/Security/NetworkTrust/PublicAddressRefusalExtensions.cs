namespace Odyssey.Abstractions.Security.NetworkTrust;

/// <summary>
/// Tells whether a failure is a screening refusal. <see cref="HttpClient"/> wraps it, since it is thrown
/// in a connect callback.
/// </summary>
public static class PublicAddressRefusalExtensions
{
    extension(Exception exception)
    {
        /// <summary>
        /// Whether the exception is or wraps, at any depth, a
        /// <see cref="PublicAddressBlockedException"/>. Every branch of an <see cref="AggregateException"/>
        /// is searched, not only the first.
        /// </summary>
        public bool IsPublicAddressRefusal()
        {
            ArgumentNullException.ThrowIfNull(exception);

            if (exception is PublicAddressBlockedException)
                return true;

            if (exception is AggregateException aggregate)
                return aggregate.InnerExceptions.Any(inner => inner.IsPublicAddressRefusal());

            return exception.InnerException is { } single && single.IsPublicAddressRefusal();
        }
    }
}
