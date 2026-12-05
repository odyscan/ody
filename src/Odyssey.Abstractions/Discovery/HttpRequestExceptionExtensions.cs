using System.Net;

namespace Odyssey.Abstractions.Discovery;

internal static class HttpRequestExceptionExtensions
{
    extension(HttpRequestException exception)
    {
        /// <summary>The server refused the request for want of a (valid) credential: 401 or 403.</summary>
        public bool IsAuthRefusal =>
            exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
    }
}
