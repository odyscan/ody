using System.CommandLine;
using System.Diagnostics;
using Odyssey.ConsoleUi.Commands;

namespace Odyssey.ConsoleUi.Tests.Commands;

public sealed class CommandSpanTests
{
    [Test]
    public async Task Invoke_Subcommand_RecordsTheCommandPathAndExitCode()
    {
        using var spans = new RecordedSpans();
        var root = RootWith("alpha", "leaf", _ => 3);

        var exitCode = await CommandSpan.InvokeAsync(root.Parse("alpha leaf"));

        var span = spans.Single("alpha leaf");
        await Assert.That(exitCode).IsEqualTo(3);
        await Assert.That(span.GetTagItem(CommandSpan.ExitCodeTag)).IsEqualTo(3);
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
    }

    [Test]
    public async Task Invoke_SuccessfulCommand_LeavesTheStatusUnset()
    {
        using var spans = new RecordedSpans();
        var root = RootWith("bravo", "leaf", _ => 0);

        await CommandSpan.InvokeAsync(root.Parse("bravo leaf"));

        await Assert.That(spans.Single("bravo leaf").Status).IsEqualTo(ActivityStatusCode.Unset);
    }

    [Test]
    public async Task Invoke_CommandWithArguments_RecordsNoneOfThem()
    {
        using var spans = new RecordedSpans();
        var root = RootWith("charlie", "leaf", _ => 0);

        await CommandSpan.InvokeAsync(root.Parse("charlie leaf --token s3cret positional"));

        var span = spans.Single("charlie leaf");
        var recorded = string.Join('|', span.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"));
        await Assert.That(recorded).DoesNotContain("s3cret");
        await Assert.That(recorded).DoesNotContain("token");
        await Assert.That(recorded).DoesNotContain("positional");
    }

    [Test]
    public async Task Invoke_ThrowingCommand_MarksTheSpanFailedAndRethrows()
    {
        using var spans = new RecordedSpans();
        var root = RootWith("delta", "leaf", _ => throw new InvalidOperationException("C:\\secret\\path"));
        var configuration = new InvocationConfiguration { EnableDefaultExceptionHandler = false };

        await Assert.That(async () => await CommandSpan.InvokeAsync(root.Parse("delta leaf"), configuration))
            .Throws<InvalidOperationException>();

        var span = spans.Single("delta leaf");
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        await Assert.That(span.GetTagItem(CommandSpan.ErrorTypeTag)).IsEqualTo(nameof(InvalidOperationException));
        await Assert.That(span.StatusDescription ?? string.Empty).DoesNotContain("secret");
    }

    [Test]
    public async Task Invoke_CancelledCommand_TagsCancelledAndLeavesTheStatusUnset()
    {
        using var spans = new RecordedSpans();
        var root = RootWith("golf", "leaf", _ => throw new OperationCanceledException());
        var configuration = new InvocationConfiguration { EnableDefaultExceptionHandler = false };

        await Assert.That(async () => await CommandSpan.InvokeAsync(root.Parse("golf leaf"), configuration))
            .Throws<OperationCanceledException>();

        var span = spans.Single("golf leaf");
#pragma warning disable TUnitAssertions0015 // The tag value is an object, which has no IsTrue/IsFalse.
        await Assert.That(span.GetTagItem(CommandSpan.CancelledTag)).IsEqualTo(true);
#pragma warning restore TUnitAssertions0015
        await Assert.That(span.GetTagItem(CommandSpan.ErrorTypeTag)).IsNull();
        await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Unset);
    }

    [Test]
    public async Task Invoke_TypoUnderARealGroup_IsNamedUnknownNotTheGroup()
    {
        using var spans = new RecordedSpans();
        var root = RootWith("hotel", "leaf", _ => 0);
        var configuration = new InvocationConfiguration { Output = TextWriter.Null, Error = TextWriter.Null };

        await CommandSpan.InvokeAsync(root.Parse("hotel leaf-typo-9c1d"), configuration);

        await Assert.That(spans.Names).IsEquivalentTo(new List<string> { CommandSpan.UnknownCommandName });
    }

    [Test]
    public async Task Invoke_UnknownCommand_IsNamedUnknownNotTheTypedText()
    {
        using var spans = new RecordedSpans();
        var root = RootWith("echo", "leaf", _ => 0);
        var configuration = new InvocationConfiguration { Output = TextWriter.Null, Error = TextWriter.Null };

        await CommandSpan.InvokeAsync(root.Parse("echo-typo-7f3a"), configuration);

        await Assert.That(spans.Names).IsEquivalentTo(new List<string> { CommandSpan.UnknownCommandName });
    }

    [Test]
    public async Task Invoke_BareRoot_RecordsNoSpan()
    {
        using var spans = new RecordedSpans();
        var root = new RootCommand("foxtrot");
        root.SetAction(_ => 0);

        await CommandSpan.InvokeAsync(root.Parse(string.Empty));

        await Assert.That(spans.Names).IsEmpty();
    }

    private static RootCommand RootWith(string group, string leaf, Func<ParseResult, int> action)
    {
        var leafCommand = new Command(leaf);
        leafCommand.Options.Add(new Option<string>("--token"));
        leafCommand.Arguments.Add(new Argument<string?>("value") { Arity = ArgumentArity.ZeroOrOne });
        leafCommand.SetAction(action);
        var groupCommand = new Command(group);
        groupCommand.Subcommands.Add(leafCommand);
        var root = new RootCommand(group);
        root.Subcommands.Add(groupCommand);
        return root;
    }
}
