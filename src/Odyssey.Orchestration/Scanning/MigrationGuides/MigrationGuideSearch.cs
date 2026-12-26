using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Odyssey.Abstractions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;

namespace Odyssey.Orchestration.Scanning.MigrationGuides;

/// <summary>
/// Picks the migration guides of an update: one per major crossed, or, when none names one, the guide that names no
/// major. A known guide wins, then one the major's release notes link to, then one in the package's repository. When
/// <see cref="NeedsRepository"/>, the host lists it unless <see cref="IsAnsweredBy"/> its kept listing, then calls
/// <see cref="Answer"/>.
/// </summary>
public sealed class MigrationGuideSearch
{
    private static readonly TimeSpan ListAgainAfter = TimeSpan.FromDays(1);

    /// <summary>A version above this major is a date or a build number, not a major.</summary>
    private const int MaxMajor = 999;

    /// <summary>.NET's release notes: no package is built there, so it has no package's guides.</summary>
    private const string DotnetReleaseNotesRepository = "dotnet/core";

    private readonly string _package;
    private readonly IReadOnlyList<MigrationGuide> _found;
    private readonly IReadOnlyList<int> _missing;

    private MigrationGuideSearch(
        string package, GitHubRepo? repository, IReadOnlyList<MigrationGuide> found, IReadOnlyList<int> missing)
    {
        _package = package;
        _found = found;
        _missing = missing;
        Repository = repository;
    }

    public GitHubRepo? Repository { get; }

    /// <summary>Whether a crossed major has no guide yet and the repository may hold one.</summary>
    [MemberNotNullWhen(true, nameof(Repository))]
    public bool NeedsRepository => Repository is not null && _missing.Count > 0;

    /// <summary>The repository of the first GitHub Releases source that is not .NET's release notes.</summary>
    public static GitHubRepo? RepositoryOf(IEnumerable<(ScanSourceType Type, string Url)> sources) =>
        sources
            .Where(source => source.Type == ScanSourceType.GitHubReleases)
            .Select(source => GitHubRepo.Parse(source.Url))
            .FirstOrDefault(repository => repository is not null
                && !repository.FullName.Equals(DotnetReleaseNotesRepository, StringComparison.OrdinalIgnoreCase));

    public static bool CrossesAMajor(string from, string to) => CrossedMajors(from, to).Count > 0;

    /// <summary>
    /// The majors crossed that none of <paramref name="guides"/> is about. One that names no major may be about any.
    /// </summary>
    public static IReadOnlyList<int> MajorsWithoutGuide(string from, string to, IReadOnlyList<MigrationGuide> guides) =>
        guides.Any(g => g.Major is null) ? [] : Missing(CrossedMajors(from, to), guides);

    /// <summary>The search for <paramref name="package"/>'s update through <paramref name="versions"/>, oldest first.</summary>
    public static MigrationGuideSearch For(
        string package, GitHubRepo? repository, string fromVersion, IReadOnlyList<VersionDelta> versions)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentOutOfRangeException.ThrowIfZero(versions.Count);
        var crossed = CrossedMajors(fromVersion, versions[^1].VersionString);
        var known = repository is null ? [] : KnownMigrationGuides.Of(repository, package, crossed);
        IReadOnlyList<MigrationGuide> found = [.. known, .. LinkedMigrationGuides.Of(Missing(crossed, known), versions)];
        return new MigrationGuideSearch(package, repository, found, Missing(crossed, found));
    }

    /// <summary>Whether <paramref name="kept"/> has the missing guides, or is too recent to list the repository again.</summary>
    public bool IsAnsweredBy(KeptMigrationGuides? kept, DateTime now) =>
        !NeedsRepository
        || (kept is not null
            && (now - kept.ListedAt < ListAgainAfter || Missing(_missing, kept.Listing.For(_package)).Count == 0));

    /// <summary>The guides found, with those <paramref name="kept"/> adds for the majors still missing.</summary>
    /// <param name="kept">The repository's listing, or null when there is none.</param>
    /// <param name="couldNotLook">
    /// Whether a guide may have been missed. The host decides: one that lists on every run may count an old listing as
    /// missed, and one that also writes reports between scans may not.
    /// </param>
    public MigrationGuideAnswer Answer(KeptMigrationGuides? kept, bool couldNotLook)
    {
        var listed = NeedsRepository && kept is not null
            ? kept.Listing.For(_package).Where(g => g.Major is not { } major || _missing.Contains(major))
            : [];
        return new MigrationGuideAnswer(Picked([.. _found, .. listed]), couldNotLook);
    }

    private static List<int> Missing(IReadOnlyList<int> majors, IReadOnlyList<MigrationGuide> guides) =>
        [.. majors.Where(major => guides.All(g => g.Major != major))];

    private static IReadOnlyList<MigrationGuide> Picked(IReadOnlyList<MigrationGuide> guides)
    {
        List<MigrationGuide> named = [.. guides.Where(g => g.Major is not null).OrderBy(g => g.Major)];
        return named.Count > 0 ? named : guides;
    }

    /// <summary>The majors above the first version's, up to the second's; empty when either is unreadable.</summary>
    private static IReadOnlyList<int> CrossedMajors(string from, string to) =>
        MajorOf(from) is { } fromMajor && MajorOf(to) is { } toMajor && toMajor > fromMajor
            ? [.. Enumerable.Range(fromMajor + 1, toMajor - fromMajor)]
            : [];

    private static int? MajorOf(string version) =>
        int.TryParse(version.TrimStart('v', 'V').Split('.', '-', '+')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
        && major <= MaxMajor
            ? major
            : null;
}
