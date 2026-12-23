using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Odyssey.Abstractions.Scanner;
using Odyssey.Orchestration.Scanning.Models;
using TUnit.Assertions.Enums;

namespace Odyssey.Orchestration.Scanning.Tests;

public sealed class PrereleaseNotesReaderTests
{
    private static readonly DateTime Released = new(2024, 01, 15, 0, 0, 0, DateTimeKind.Utc);

    private static readonly VersionEnrichment Beta =
        new(ScanSourceType.Changelog, "- Beta", Kind: EnrichmentKind.ChangelogSection);

    private readonly FakeScannerRegistrations _registrations = new();
    private readonly IVersionEnricher _enricher = Substitute.For<IVersionEnricher>();

    [Test]
    public async Task ReadAsync_SourceWithNotes_GivesThemToEachPrerelease()
    {
        Answer("2.0.0-beta.1", Released).Returns(Beta);
        Answer("2.0.0-rc.1", null).Returns((VersionEnrichment?)null);

        List<VersionDelta> line = [new("2.0.0-beta.1", Released, [], null), new("2.0.0-rc.1", DateTime.MinValue, [], null)];

        var read = await ReadAsync(line);

        await Assert.That(read.Select(d => d.VersionString))
            .IsEquivalentTo(["2.0.0-rc.1", "2.0.0-beta.1"], CollectionOrdering.Matching);
        await Assert.That(read[0].Enrichments).IsEmpty();
        await Assert.That(read[1].Enrichments.Single().Text).IsEqualTo("- Beta");
        await Assert.That(read.Any(d => d.HasUnansweredSource)).IsFalse()
            .Because("a source with no notes for a version did answer");
    }

    [Test]
    public async Task ReadAsync_SourceThatFails_IsMarkedOnTheVersion()
    {
        Answer("2.0.0-rc.1", Released).ThrowsAsync(new HttpRequestException("gone"));

        var read = await ReadAsync([new VersionDelta("2.0.0-rc.1", Released, [], null)]);

        await Assert.That(read.Single().HasUnansweredSource).IsTrue();
    }

    [Test]
    public async Task ReadAsync_FiveInARowWithoutNotes_LeavesOutTheRestOfTheirLineOnly()
    {
        Answer("2.0.0-beta.4", Released).Returns(Beta);

        var read = await ReadAsync(Betas("2.0.0", 11), Betas("3.0.0", 2));

        string[] asked = [.. NewestFirst("2.0.0", 11, 7), .. NewestFirst("3.0.0", 2, 1)];
        await Assert.That(read.Select(d => d.VersionString)).IsEquivalentTo(asked, CollectionOrdering.Matching);
    }

    [Test]
    public async Task ReadAsync_FewerThanFiveInARowWithoutNotes_ReadsOn()
    {
        Answer("2.0.0-beta.4", Released).Returns(Beta);

        var read = await ReadAsync(Betas("2.0.0", 8));

        await Assert.That(read).Count().IsEqualTo(8);
    }

    [Test]
    public async Task ReadAsync_FiveInARowWithOnlyRegistryNotes_LeavesOutTheRest()
    {
        _enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns(Beta with { Kind = EnrichmentKind.RegistryMetadata });

        var read = await ReadAsync(Betas("2.0.0", 11));

        await Assert.That(read).Count().IsEqualTo(5);
    }

    private static List<VersionDelta> Betas(string version, int count) =>
        [.. Enumerable.Range(1, count).Select(n => new VersionDelta($"{version}-beta.{n}", Released, [], null))];

    private static IEnumerable<string> NewestFirst(string version, int newest, int oldest) =>
        Enumerable.Range(oldest, newest - oldest + 1).Reverse().Select(n => $"{version}-beta.{n}");

    private Task<VersionEnrichment?> Answer(string version, DateTime? releasedAt) =>
        _enricher.EnrichVersionAsync(Arg.Any<SourceDescriptor>(), version, releasedAt, Arg.Any<CancellationToken>());

    private Task<IReadOnlyList<VersionDelta>> ReadAsync(params IReadOnlyList<VersionDelta>[] lines)
    {
        var sources = IntegrationScannerServiceSetup.ScanWith(_registrations, _enricher).Sources;
        var reader = new PrereleaseNotesReader(
            new VersionSourceFactory(_registrations, NullLogger<VersionSourceFactory>.Instance),
            TimeProvider.System,
            NullLogger<PrereleaseNotesReader>.Instance);
        return reader.ReadAsync(sources, lines, CancellationToken.None);
    }
}
