using Odyssey.ConsoleUi.Parsing;
using Odyssey.ConsoleUi.Repl;
using Odyssey.ConsoleUi.Tests.Repl;
using TUnit.Assertions.Enums;

namespace Odyssey.ConsoleUi.Tests;

public sealed class TypedLineTests
{
    private static TypedLine Read(string text) =>
        TypedLine.Read(text, CommandRegistryFactory.Create(SyntheticCli.BuildRoot(), includeWorkspaceCommands: true));

    private static TypedWordKind[] Kinds(string text) => [.. Read(text).Words.Select(word => word.Kind)];

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Read_NoWords_HasNoWordsAndNoCommand(string text)
    {
        var line = Read(text);

        await Assert.That(line.Words).IsEmpty();
        await Assert.That(line.Command).IsNull();
        await Assert.That(line.CommandWordCount).IsEqualTo(0);
    }

    [Test]
    public async Task Read_UnknownWord_IsUnknownWithNoCommand()
    {
        var line = Read("bogus");

        await Assert.That(line.Command).IsNull();
        await Assert.That(Kinds("bogus")).IsEquivalentTo(new[] { TypedWordKind.Unknown }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_MultiWordCommand_CountsBothWords()
    {
        var line = Read("report show --format x");

        await Assert.That(line.Command!.Name).IsEqualTo("report show");
        await Assert.That(line.CommandWordCount).IsEqualTo(2);
        await Assert.That(Kinds("report show --format x")).IsEquivalentTo(
            new[] { TypedWordKind.Command, TypedWordKind.Command, TypedWordKind.Flag, TypedWordKind.Value }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_GroupWordAlone_IsACommandWordButNamesNoCommand()
    {
        var line = Read("report");

        await Assert.That(line.Command).IsNull();
        await Assert.That(line.CommandWordCount).IsEqualTo(0);
        await Assert.That(Kinds("report")).IsEquivalentTo(new[] { TypedWordKind.Command }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_CommandAlias_ResolvesToTheCanonicalCommand()
    {
        var line = Read("repeat -p .");

        await Assert.That(line.Command!.Name).IsEqualTo("echo");
        await Assert.That(Kinds("repeat -p .")).IsEquivalentTo(
            new[] { TypedWordKind.Command, TypedWordKind.Flag, TypedWordKind.Value }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_CommandThenValue_IsCommandAndValue()
    {
        await Assert.That(Kinds("greet world")).IsEquivalentTo(new[] { TypedWordKind.Command, TypedWordKind.Value }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_ExtraSpaces_KeepEachWordsStart()
    {
        var starts = Read("  echo  --path .").Words.Select(word => word.Start);

        await Assert.That(starts).IsEquivalentTo(new[] { 2, 8, 15 }, CollectionOrdering.Matching);
    }
}
