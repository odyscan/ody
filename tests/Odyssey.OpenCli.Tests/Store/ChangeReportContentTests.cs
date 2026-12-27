using System.Text.Json;
using Odyssey.OpenCli.Store;
using Odyssey.Reporting.Models;

namespace Odyssey.OpenCli.Tests.Store;

public sealed class ChangeReportContentTests
{
    private static readonly ChangeReportContent AllRead = new(
        DateTime.UnixEpoch,
        new ChangeReportResult("body", Severity.High, new ChangeReportMetadata([], [], [], [])),
        [],
        [],
        [])
    {
        HasReadPublicApi = true,
        UnreadNotesPages = [],
    };

    [Test]
    public async Task WithUnread_EveryMarkedFact_ReadsBackAsUnread()
    {
        foreach (var fact in Enum.GetValues<UnreadFacts>().Where(fact => fact != UnreadFacts.NotesPages))
        {
            await Assert.That(AllRead.WithUnread(fact).Unread).IsEqualTo(fact);
        }
    }

    [Test]
    public async Task Serialize_UnreadFacts_AreStoredOnlyAsTheirMarks()
    {
        var stored = JsonSerializer.SerializeToNode(AllRead.WithUnread(UnreadFacts.CompareLink))!.AsObject();

        await Assert.That(stored.ContainsKey(nameof(ChangeReportContent.Unread))).IsFalse();
        await Assert.That((bool)stored[nameof(ChangeReportContent.HasUnreadCompareLink)]!).IsTrue();
    }
}
