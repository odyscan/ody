using Odyssey.Abstractions.Scanner;
using Odyssey.OpenCli.Reporting;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Reporting;

/// <summary>What a fact that one scan read and another could not means for updating the open report.</summary>
public sealed class ReportRefreshTests
{
    private static readonly ChangeReportContent AllRead = new(
        DateTime.UnixEpoch,
        new ChangeReportResult("body", Severity.High, new ChangeReportMetadata([], [], [], [])),
        [Version(notes: null)],
        [],
        [])
    {
        HasReadPublicApi = true,
        UnreadNotesPages = [],
    };

    [Test]
    [Arguments(ReportFact.NotesOrGuides)]
    [Arguments(ReportFact.CompareLink)]
    [Arguments(ReportFact.PublicApi)]
    [Arguments(ReportFact.NotesPages)]
    public async Task MayImprove_OneFactUnread_IsWorthAnotherLook(ReportFact fact)
    {
        await Assert.That(ReportRefresh.MayImprove(Without(fact), AllRead.IntermediateVersions)).IsTrue();
    }

    [Test]
    public async Task MayImprove_EverythingRead_IsNotWorthAnotherLook()
    {
        await Assert.That(ReportRefresh.MayImprove(AllRead, AllRead.IntermediateVersions)).IsFalse();
    }

    [Test]
    [Arguments(ReportFact.NotesOrGuides)]
    [Arguments(ReportFact.CompareLink)]
    [Arguments(ReportFact.PublicApi)]
    [Arguments(ReportFact.NotesPages)]
    public async Task Improves_UnreadFactIsReadLater_UpdatesTheReport(ReportFact fact)
    {
        await Assert.That(new ReportRefresh(Without(fact), AllRead).Improves).IsTrue();
    }

    [Test]
    [Arguments(ReportFact.NotesOrGuides)]
    [Arguments(ReportFact.CompareLink)]
    [Arguments(ReportFact.PublicApi)]
    [Arguments(ReportFact.NotesPages)]
    public async Task Improves_FactIsStillUnread_LeavesTheReport(ReportFact fact)
    {
        await Assert.That(new ReportRefresh(Without(fact), Without(fact)).Improves).IsFalse();
    }

    [Test]
    [Arguments(ReportFact.NotesOrGuides, true)]
    [Arguments(ReportFact.CompareLink, true)]
    [Arguments(ReportFact.PublicApi, false)]
    [Arguments(ReportFact.NotesPages, true)]
    public async Task Improves_NotesGainedWhileAReadFactGoesUnread_OnlyThePublicApiHoldsTheReportBack(ReportFact fact, bool improves)
    {
        var found = Without(fact) with { IntermediateVersions = [Version("- Added a browser build")] };

        await Assert.That(new ReportRefresh(AllRead, found).Improves).IsEqualTo(improves);
    }

    [Test]
    public async Task Improves_NotesOfAnUnknownKind_AreNeitherBetterNorWorse()
    {
        var known = AllRead with { IntermediateVersions = [Version("- Added a browser build")] };
        var unknown = AllRead with { IntermediateVersions = [Version("- Fixed a typo") with { NotesKind = null }] };

        await Assert.That(new ReportRefresh(unknown, known).Improves).IsFalse();
        await Assert.That(new ReportRefresh(known, unknown).Improves).IsFalse();
    }

    private static ChangeReportContent Without(ReportFact fact) => fact switch
    {
        ReportFact.NotesOrGuides => AllRead with { HasUnreadNotes = true },
        ReportFact.CompareLink => AllRead with { HasUnreadCompareLink = true },
        ReportFact.PublicApi => AllRead with { HasReadPublicApi = false },
        ReportFact.NotesPages => AllRead with { UnreadNotesPages = null },
        _ => throw new ArgumentOutOfRangeException(nameof(fact), fact, "Not a fact of a report."),
    };

    private static ChangeReportContent.IntermediateVersion Version(string? notes) =>
        new("2.0.0", DateTime.UnixEpoch, notes is null ? [] : [notes])
        {
            NotesKind = notes is null ? null : EnrichmentKind.PublishedRelease,
        };
}
