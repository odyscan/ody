namespace Odyssey.Orchestration.Enrichers.Tests;

public sealed class ReleaseEntryTests
{
    [Test]
    [Arguments("")]
    [Arguments("* Foo 1.2.0\n* Bar 1.2.0")]
    [Arguments("## Foo 1.2.0\n\n  \n## Bar 1.2.0\n")]
    [Arguments("```\n* Foo 1.2.0\n  * In a block that never closes")]
    public async Task In_NoEntryWithText_IsEmpty(string body) =>
        await Assert.That(ReleaseEntry.In(body)).IsEmpty();

    [Test]
    [Arguments(500, 1)]
    [Arguments(501, 0)]
    public async Task In_TitleLine_IsReadUpToItsLimit(int length, int expected)
    {
        var title = $"* {new string('a', length - 6)} 1.0";

        await Assert.That(ReleaseEntry.In($"{title}\n  * Fix").Count()).IsEqualTo(expected);
    }

    [Test]
    public async Task In_MoreEntriesThanTheLimit_StopsThere()
    {
        var body = string.Concat(Enumerable.Range(0, ReleaseEntry.MaxEntries + 5).Select(i => $"* P{i} 1.0\n  * Fix\n"));

        await Assert.That(ReleaseEntry.In(body).Count()).IsEqualTo(ReleaseEntry.MaxEntries);
    }

    [Test]
    [Arguments("## Foo 1.2.0\n- A change\n  ## Bar 1.2.0\n- Another")]
    [Arguments("  ## Foo 1.2.0\n  - A change\n  ## Bar 1.2.0\n  - Another")]
    [Arguments("  * Foo 1.2.0\n\t* A change\n  * Bar 1.2.0\n\t* Another")]
    public async Task TextOf_IndentedLines_EndsAtTheNextPackage(string body)
    {
        var entries = ReleaseEntry.In(body).ToArray();

        await Assert.That(entries.Select(e => e.Name)).IsEquivalentTo(["Foo", "Bar"]);
        await Assert.That(ReleaseEntry.TextOf(entries[..1], body)[2..]).IsEqualTo("A change");
    }
}
