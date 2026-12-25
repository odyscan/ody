using Microsoft.Extensions.Logging;
using Odyssey.Abstractions;

namespace Odyssey.NuGet.Scanner;

/// <summary>
/// The registration indexes and pages feeds answered with lately, so a scan that lists a package's versions does not
/// read them again for each one.
/// </summary>
internal sealed class NuGetRegistrationCache(TimeProvider clock, ILogger logger)
{
    /// <summary>Short, since the cache can outlive a scan and a revoked credential must stop reading a private feed.</summary>
    internal static readonly TimeSpan Duration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The largest document kept, above nuget.org's biggest pages. A feed picks its documents' size, so with the entry
    /// limits below this keeps the cache under 96 MB of JSON, which takes a few times that once parsed. A bigger document
    /// is read again when needed.
    /// </summary>
    internal const int MaxDocumentBytes = 1024 * 1024;

    private const int MaxIndexes = 32;

    private const int MaxPages = 64;

    public ExpiringCache<NuGetFeedRequest, RegistrationIndex?> Indexes { get; } =
        new("NuGet registration-index", Duration, MaxIndexes, logger, clock);

    public ExpiringCache<NuGetFeedRequest, RegistrationPage?> Pages { get; } =
        new("NuGet registration-page", Duration, MaxPages, logger, clock);
}
